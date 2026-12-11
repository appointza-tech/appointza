using appointza.Models;
using appointza.Utils;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Search;
using MailKit.Security;
using MimeKit;
using System.Data.Common;
using System.Text;

namespace appointza.Services
{
    /// <summary>
    /// Sends and receives mail using the organisation's connected email integration (Gmail app password / SMTP).
    /// </summary>
    public class OrganisationEmailMailService
    {
        private readonly IDbProvider _dbProvider;
        private readonly RequestState _requestState;
        private readonly SecretProtector _secretProtector;
        private readonly ILogger<OrganisationEmailMailService> _logger;

        public OrganisationEmailMailService(
            IDbProvider dbProvider,
            RequestState requestState,
            SecretProtector secretProtector,
            ILogger<OrganisationEmailMailService> logger)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
            _secretProtector = secretProtector;
            _logger = logger;
        }

        public async Task<OrgEmailSmtpCredentials> ResolveCredentials(long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);
            return await LoadCredentials(db, orgId);
        }

        public async Task<EmailConnectionStatusDto> GetConnectionStatusAsync(long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);

            string sql = @"
                SELECT oi.id AS integration_id, oi.connection_name, oi.status,
                       ec.email_provider, ec.email_address, ec.sender_name, ec.reply_to,
                       ec.smtp_host, ec.smtp_port,
                       EXISTS (
                           SELECT 1 FROM integration_secrets s
                           WHERE s.integration_id = oi.id
                             AND s.secret_type = @secret_type
                             AND COALESCE(s.encrypted_value, '') <> ''
                       ) AS has_smtp_password
                FROM organization_integrations oi
                INNER JOIN email_connections ec ON ec.integration_id = oi.id
                WHERE oi.organisation_id = @organisation_id
                  AND oi.provider = 'email'
                  AND COALESCE(oi.is_active, TRUE) = TRUE
                ORDER BY CASE WHEN oi.status = 'connected' THEN 0 ELSE 1 END, oi.updated_at DESC
                LIMIT 1;";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "secret_type", DbTypes.Types.String).Value = IntegrationSecretTypes.SmtpPassword;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync())
            {
                return new EmailConnectionStatusDto { connected = false };
            }

            bool hasSecret = reader["has_smtp_password"] != DBNull.Value && Convert.ToBoolean(reader["has_smtp_password"]);
            string email = reader["email_address"]?.ToString() ?? "";
            string status = reader["status"]?.ToString() ?? "";
            return new EmailConnectionStatusDto
            {
                connected = string.Equals(status, IntegrationStatuses.Connected, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(email)
                    && hasSecret,
                integration_id = Convert.ToInt64(reader["integration_id"]),
                connection_name = reader["connection_name"]?.ToString() ?? "",
                email_provider = reader["email_provider"]?.ToString() ?? "gmail",
                email_address = email,
                sender_name = reader["sender_name"]?.ToString() ?? "",
                reply_to = reader["reply_to"]?.ToString() ?? "",
                smtp_host = reader["smtp_host"]?.ToString() ?? "",
                smtp_port = reader["smtp_port"] == DBNull.Value ? 587 : Convert.ToInt32(reader["smtp_port"]),
                has_smtp_password = hasSecret,
            };
        }

        public async Task<EmailVerifyConnectionResult> VerifyConnectionAsync(long organisationId = 0)
        {
            var creds = await ResolveCredentials(organisationId);
            if (string.IsNullOrWhiteSpace(creds.email_address))
                throw new Exception("Email address is required.");
            if (string.IsNullOrWhiteSpace(creds.smtp_host))
                throw new Exception("SMTP host is not configured.");
            if (string.IsNullOrWhiteSpace(creds.smtp_password))
                throw new Exception("App password / code is missing. Save your app password first.");

            var username = string.IsNullOrWhiteSpace(creds.smtp_username) ? creds.email_address : creds.smtp_username;

            using (var smtp = new SmtpClient())
            {
                var secure = ResolveSecureSocketOptions(creds.smtp_tls_mode, creds.smtp_port);
                await smtp.ConnectAsync(creds.smtp_host, creds.smtp_port > 0 ? creds.smtp_port : 587, secure);
                await smtp.AuthenticateAsync(username, creds.smtp_password);
                await smtp.DisconnectAsync(true);
            }

            bool imapOk = false;
            if (!string.IsNullOrWhiteSpace(creds.imap_host))
            {
                try
                {
                    using var imap = new ImapClient();
                    await imap.ConnectAsync(creds.imap_host, creds.imap_port > 0 ? creds.imap_port : 993, SecureSocketOptions.SslOnConnect);
                    await imap.AuthenticateAsync(username, creds.smtp_password);
                    await imap.DisconnectAsync(true);
                    imapOk = true;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "IMAP verification failed for {Email}", creds.email_address);
                }
            }

            return new EmailVerifyConnectionResult
            {
                success = true,
                smtp_ok = true,
                imap_ok = imapOk,
                message = imapOk
                    ? $"Verified {creds.email_address} — SMTP sending and IMAP inbox sync are both ready."
                    : $"Verified SMTP sending for {creds.email_address}. (Enable IMAP in mailbox settings to sync replies.)",
            };
        }

        public async Task<EmailMessageDto> ReplyAsync(EmailReplyReq req, long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            var creds = await ResolveCredentials(orgId);
            var body = (req.body_text ?? "").Trim();
            if (string.IsNullOrEmpty(body))
                throw new Exception("Reply message is required.");

            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);

            string targetEmail = (req.to_email ?? "").Trim();
            string subject = (req.subject ?? "").Trim();
            string inReplyTo = "";

            if (req.message_id > 0)
            {
                string findSql = @"
                    SELECT from_address, to_address, direction, subject, provider_message_id
                    FROM email_messages
                    WHERE id = @id AND organisation_id = @organisation_id
                    LIMIT 1;";
                using var findCmd = db.GetCommand(findSql);
                db.AddParameter(findCmd, "id", DbTypes.Types.Long).Value = req.message_id;
                db.AddParameter(findCmd, "organisation_id", DbTypes.Types.Long).Value = orgId;
                using var reader = await db.Execute(findCmd);
                if (!await reader.ReadAsync())
                {
                    throw new Exception("Email message not found.");
                }
                string dir = reader["direction"]?.ToString() ?? "inbound";
                string origFrom = reader["from_address"]?.ToString() ?? "";
                string origTo = reader["to_address"]?.ToString() ?? "";
                string origSubj = reader["subject"]?.ToString() ?? "";
                inReplyTo = reader["provider_message_id"]?.ToString() ?? "";

                if (string.IsNullOrWhiteSpace(targetEmail))
                {
                    targetEmail = string.Equals(dir, "outbound", StringComparison.OrdinalIgnoreCase)
                        ? origTo
                        : origFrom;
                }
                if (string.IsNullOrWhiteSpace(subject))
                {
                    subject = origSubj.StartsWith("Re:", StringComparison.OrdinalIgnoreCase)
                        ? origSubj
                        : string.IsNullOrWhiteSpace(origSubj) ? "Re: Your message" : $"Re: {origSubj}";
                }
            }

            if (string.IsNullOrWhiteSpace(targetEmail))
                throw new Exception("Recipient email address is required.");
            if (string.IsNullOrWhiteSpace(subject))
                subject = "Re: Your message";

            string sentMessageId = await SendWithCredentialsAsync(
                creds,
                targetEmail,
                subject,
                body,
                bodyHtml: null,
                inReplyTo: inReplyTo);

            return await LogOutboundAsync(
                db,
                orgId,
                creds.integration_id,
                targetEmail,
                subject,
                body,
                sentMessageId,
                creds.email_address);
        }

        public async Task SendAsync(
            string toEmail,
            string subject,
            string bodyText,
            string? bodyHtml = null,
            long organisationId = 0)
        {
            var creds = await ResolveCredentials(organisationId);
            await SendWithCredentialsAsync(creds, toEmail, subject, bodyText, bodyHtml);
        }

        public async Task<string> SendWithCredentialsAsync(
            OrgEmailSmtpCredentials creds,
            string toEmail,
            string subject,
            string bodyText,
            string? bodyHtml = null,
            string? inReplyTo = null)
        {
            if (string.IsNullOrWhiteSpace(toEmail))
                throw new Exception("Recipient email is required.");
            if (string.IsNullOrWhiteSpace(creds.smtp_host))
                throw new Exception("SMTP host is not configured. Connect email with your App name & code first.");
            if (string.IsNullOrWhiteSpace(creds.smtp_password))
                throw new Exception("App password / code is missing. Re-save your email connection.");

            var message = new MimeMessage();
            var fromName = string.IsNullOrWhiteSpace(creds.sender_name) ? creds.email_address : creds.sender_name;
            message.From.Add(new MailboxAddress(fromName, creds.email_address));
            message.To.Add(MailboxAddress.Parse(toEmail.Trim()));
            if (!string.IsNullOrWhiteSpace(creds.reply_to))
            {
                message.ReplyTo.Add(MailboxAddress.Parse(creds.reply_to.Trim()));
            }
            message.Subject = subject?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(inReplyTo))
            {
                var cleanRef = inReplyTo.Trim().Trim('<', '>');
                if (!string.IsNullOrEmpty(cleanRef))
                {
                    message.InReplyTo = cleanRef;
                    message.References.Add(cleanRef);
                }
            }

            var builder = new BodyBuilder
            {
                TextBody = bodyText ?? "",
            };
            if (!string.IsNullOrWhiteSpace(bodyHtml))
            {
                builder.HtmlBody = bodyHtml;
            }
            message.Body = builder.ToMessageBody();

            using var client = new SmtpClient();
            var secure = ResolveSecureSocketOptions(creds.smtp_tls_mode, creds.smtp_port);
            await client.ConnectAsync(creds.smtp_host, creds.smtp_port > 0 ? creds.smtp_port : 587, secure);
            await client.AuthenticateAsync(
                string.IsNullOrWhiteSpace(creds.smtp_username) ? creds.email_address : creds.smtp_username,
                creds.smtp_password);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
            return message.MessageId ?? "";
        }

        public async Task<EmailInboxSyncResult> SyncInbox(int maxMessages = 40, long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            var creds = await ResolveCredentials(orgId);
            if (string.IsNullOrWhiteSpace(creds.imap_host))
            {
                throw new Exception("IMAP host could not be resolved for this provider.");
            }

            int fetched = 0;
            int inserted = 0;

            using (var client = new ImapClient())
            {
                await client.ConnectAsync(creds.imap_host, creds.imap_port > 0 ? creds.imap_port : 993, SecureSocketOptions.SslOnConnect);
                await client.AuthenticateAsync(
                    string.IsNullOrWhiteSpace(creds.smtp_username) ? creds.email_address : creds.smtp_username,
                    creds.smtp_password);
                var inbox = client.Inbox;
                await inbox.OpenAsync(MailKit.FolderAccess.ReadOnly);

                var uids = await inbox.SearchAsync(SearchQuery.All);
                var take = uids.TakeLast(Math.Clamp(maxMessages, 1, 100)).ToList();
                fetched = take.Count;

                using var db = await _dbProvider.GetDb();
                await db.Connect();
                await EnsureSchema(db);

                foreach (var uid in take)
                {
                    var msg = await inbox.GetMessageAsync(uid);
                    var providerId = msg.MessageId?.Trim() ?? $"imap:{uid}";
                    var from = msg.From.Mailboxes.FirstOrDefault()?.Address ?? msg.From.ToString();
                    var to = msg.To.Mailboxes.FirstOrDefault()?.Address ?? creds.email_address;
                    var subject = msg.Subject ?? "";
                    var text = msg.TextBody ?? StripHtml(msg.HtmlBody ?? "");
                    var preview = text.Length > 480 ? text[..480] : text;
                    var received = msg.Date.UtcDateTime;

                    if (await InsertInboundMessage(db, orgId, creds.integration_id, providerId, from, to, subject, text, preview, received))
                    {
                        inserted++;
                    }
                }

                await client.DisconnectAsync(true);
            }

            return new EmailInboxSyncResult
            {
                fetched = fetched,
                inserted = inserted,
                message = inserted > 0
                    ? $"Synced {inserted} new message(s) from {fetched} fetched."
                    : fetched > 0
                        ? "Inbox checked — no new messages."
                        : "Inbox is empty.",
            };
        }

        public async Task<List<EmailMessageDto>> ListMessages(int limit = 50, long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);

            var list = new List<EmailMessageDto>();
            string sql = @"
                SELECT id, organisation_id, integration_id, direction, provider_message_id,
                       from_address, to_address, subject, body_preview, body_text, received_at, created_at
                FROM email_messages
                WHERE organisation_id = @organisation_id
                ORDER BY COALESCE(received_at, created_at) DESC, id DESC
                LIMIT @limit;";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = Math.Clamp(limit, 1, 200);
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                list.Add(MapMessage(reader));
            }
            return list;
        }

        /// <summary>
        /// Recent outbound rows for the org email log (CRM). Status is "sent" for logged
        /// successful sends (rows are written after send). Retry creates a new outbound row.
        /// </summary>
        public async Task<List<EmailMessageDto>> ListOutboundMessages(int limit = 50, long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);

            var list = new List<EmailMessageDto>();
            string sql = @"
                SELECT id, organisation_id, integration_id, direction, provider_message_id,
                       from_address, to_address, subject, body_preview, body_text, received_at, created_at
                FROM email_messages
                WHERE organisation_id = @organisation_id
                  AND LOWER(COALESCE(direction, '')) = 'outbound'
                ORDER BY COALESCE(received_at, created_at) DESC, id DESC
                LIMIT @limit;";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = Math.Clamp(limit, 1, 200);
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                var item = MapMessage(reader);
                item.direction = "outbound";
                item.status = "sent";
                list.Add(item);
            }
            return list;
        }

        /// <summary>
        /// Re-sends an outbound email_messages row for the current org and logs a new attempt.
        /// </summary>
        public async Task<EmailSendResult> RetryOutboundAsync(long messageId, long organisationId = 0)
        {
            long orgId = organisationId > 0 ? organisationId : RequireOrg();
            if (messageId <= 0)
                throw new ArgumentException("Email log id is required.");

            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureSchema(db);

            EmailMessageDto? source = null;
            string findSql = @"
                SELECT id, organisation_id, integration_id, direction, provider_message_id,
                       from_address, to_address, subject, body_preview, body_text, received_at, created_at
                FROM email_messages
                WHERE id = @id AND organisation_id = @organisation_id
                LIMIT 1;";
            using (var findCmd = db.GetCommand(findSql))
            {
                db.AddParameter(findCmd, "id", DbTypes.Types.Long).Value = messageId;
                db.AddParameter(findCmd, "organisation_id", DbTypes.Types.Long).Value = orgId;
                using var reader = await db.Execute(findCmd);
                if (await reader.ReadAsync())
                {
                    source = MapMessage(reader);
                }
            }

            if (source == null)
                throw new InvalidOperationException("Email log entry not found.");
            if (!string.Equals(source.direction, "outbound", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only outbound email log entries can be retried.");
            if (string.IsNullOrWhiteSpace(source.to_address))
                throw new InvalidOperationException("Stored recipient address is missing; cannot retry.");

            var subject = string.IsNullOrWhiteSpace(source.subject) ? "(no subject)" : source.subject;
            var body = !string.IsNullOrWhiteSpace(source.body_text)
                ? source.body_text
                : (source.body_preview ?? "");

            try
            {
                var creds = await ResolveCredentials(orgId);
                var sentMessageId = await SendWithCredentialsAsync(
                    creds,
                    source.to_address.Trim(),
                    subject,
                    body,
                    bodyHtml: null);

                await LogOutboundAsync(
                    db,
                    orgId,
                    creds.integration_id,
                    source.to_address.Trim(),
                    subject,
                    body,
                    sentMessageId,
                    creds.email_address);

                return new EmailSendResult
                {
                    success = true,
                    message = $"Resent to {source.to_address}.",
                    sent_count = 1,
                    failed_count = 0,
                    campaign = null,
                };
            }
            catch (Exception ex)
            {
                if (ex is ArgumentException or InvalidOperationException
                    || ex.GetType() == typeof(Exception))
                {
                    throw;
                }

                _logger.LogError(ex, "Retry outbound email {MessageId} for org {OrgId} failed", messageId, orgId);
                throw new InvalidOperationException(
                    "Could not resend this email. Check the email connection and try again.");
            }
        }

        public async Task<EmailMessageDto> LogOutboundAsync(
            IDb db,
            long orgId,
            long integrationId,
            string toEmail,
            string subject,
            string bodyPreview,
            string providerMessageId = "",
            string fromEmail = "")
        {
            var now = DateTime.UtcNow;
            var preview = Truncate(bodyPreview ?? "", 480);
            var fullBody = bodyPreview ?? "";
            string sql = @"
                INSERT INTO email_messages (
                    organisation_id, integration_id, direction, provider_message_id,
                    from_address, to_address, subject, body_preview, body_text, received_at, created_at
                ) VALUES (
                    @organisation_id, @integration_id, 'outbound', @provider_message_id,
                    @from_address, @to_address, @subject, @body_preview, @body_text, @received_at, @created_at
                )
                RETURNING id;";
            long insertedId = 0;
            using (var command = db.GetCommand(sql))
            {
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(command, "integration_id", DbTypes.Types.Long).Value = integrationId > 0 ? integrationId : (object)DBNull.Value;
                db.AddParameter(command, "provider_message_id", DbTypes.Types.String).Value = providerMessageId ?? "";
                db.AddParameter(command, "from_address", DbTypes.Types.String).Value = fromEmail ?? "";
                db.AddParameter(command, "to_address", DbTypes.Types.String).Value = toEmail ?? "";
                db.AddParameter(command, "subject", DbTypes.Types.String).Value = subject ?? "";
                db.AddParameter(command, "body_preview", DbTypes.Types.String).Value = preview;
                db.AddParameter(command, "body_text", DbTypes.Types.String).Value = fullBody;
                db.AddParameter(command, "received_at", DbTypes.Types.DateTime).Value = now;
                db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = now;
                using var reader = await db.Execute(command);
                if (await reader.ReadAsync())
                {
                    insertedId = Convert.ToInt64(reader["id"]);
                }
            }
            return new EmailMessageDto
            {
                id = insertedId,
                organisation_id = orgId,
                integration_id = integrationId > 0 ? integrationId : null,
                direction = "outbound",
                provider_message_id = providerMessageId ?? "",
                from_address = fromEmail ?? "",
                to_address = toEmail ?? "",
                subject = subject ?? "",
                body_preview = preview,
                body_text = fullBody,
                received_at = now,
                created_at = now,
            };
        }

        private async Task<bool> InsertInboundMessage(
            IDb db,
            long orgId,
            long integrationId,
            string providerId,
            string from,
            string to,
            string subject,
            string bodyText,
            string preview,
            DateTime receivedAt)
        {
            string existsSql = @"
                SELECT 1 FROM email_messages
                WHERE organisation_id = @organisation_id AND provider_message_id = @provider_message_id
                LIMIT 1;";
            using (var existsCmd = db.GetCommand(existsSql))
            {
                db.AddParameter(existsCmd, "organisation_id", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(existsCmd, "provider_message_id", DbTypes.Types.String).Value = providerId;
                using var reader = await db.Execute(existsCmd);
                if (await reader.ReadAsync()) return false;
            }

            string sql = @"
                INSERT INTO email_messages (
                    organisation_id, integration_id, direction, provider_message_id,
                    from_address, to_address, subject, body_preview, body_text, received_at, created_at
                ) VALUES (
                    @organisation_id, @integration_id, 'inbound', @provider_message_id,
                    @from_address, @to_address, @subject, @body_preview, @body_text, @received_at, @created_at
                );";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "integration_id", DbTypes.Types.Long).Value = integrationId > 0 ? integrationId : (object)DBNull.Value;
            db.AddParameter(command, "provider_message_id", DbTypes.Types.String).Value = providerId ?? "";
            db.AddParameter(command, "from_address", DbTypes.Types.String).Value = from ?? "";
            db.AddParameter(command, "to_address", DbTypes.Types.String).Value = to ?? "";
            db.AddParameter(command, "subject", DbTypes.Types.String).Value = Truncate(subject ?? "", 500);
            db.AddParameter(command, "body_preview", DbTypes.Types.String).Value = Truncate(preview ?? "", 480);
            db.AddParameter(command, "body_text", DbTypes.Types.String).Value = bodyText ?? "";
            db.AddParameter(command, "received_at", DbTypes.Types.DateTime).Value = receivedAt;
            db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
            return true;
        }

        private async Task<OrgEmailSmtpCredentials> LoadCredentials(IDb db, long orgId)
        {
            string sql = @"
                SELECT oi.id AS integration_id, oi.connection_name, ec.email_provider, ec.email_address, ec.sender_name, ec.reply_to,
                       ec.smtp_host, ec.smtp_port, ec.smtp_tls_mode, ec.smtp_username
                FROM organization_integrations oi
                INNER JOIN email_connections ec ON ec.integration_id = oi.id
                WHERE oi.organisation_id = @organisation_id
                  AND oi.provider = 'email'
                  AND COALESCE(oi.is_active, TRUE) = TRUE
                ORDER BY CASE WHEN oi.status = 'connected' THEN 0 ELSE 1 END, oi.updated_at DESC
                LIMIT 1;";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;

            // Read all fields then dispose the reader before any second query on this connection
            // (Npgsql forbids concurrent commands while a reader is open).
            OrgEmailSmtpCredentials creds;
            await using (var reader = await db.Execute(command))
            {
                if (!await reader.ReadAsync())
                {
                    throw new Exception("No email connection found. Connect Gmail/SMTP with your App name & code first.");
                }

                creds = new OrgEmailSmtpCredentials
                {
                    integration_id = Convert.ToInt64(reader["integration_id"]),
                    connection_name = HasColumn(reader, "connection_name") ? reader["connection_name"]?.ToString() ?? "" : "",
                    email_provider = reader["email_provider"]?.ToString() ?? "gmail",
                    email_address = reader["email_address"]?.ToString() ?? "",
                    sender_name = reader["sender_name"]?.ToString() ?? "",
                    reply_to = reader["reply_to"]?.ToString() ?? "",
                    smtp_host = reader["smtp_host"]?.ToString() ?? "",
                    smtp_port = reader["smtp_port"] == DBNull.Value ? 587 : Convert.ToInt32(reader["smtp_port"]),
                    smtp_tls_mode = reader["smtp_tls_mode"]?.ToString() ?? "starttls",
                    smtp_username = reader["smtp_username"]?.ToString() ?? "",
                };
            }

            ApplyProviderDefaults(creds);
            creds.smtp_password = await LoadSmtpPassword(db, creds.integration_id);
            return creds;
        }

        private static void ApplyProviderDefaults(OrgEmailSmtpCredentials creds)
        {
            var provider = (creds.email_provider ?? "gmail").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(creds.smtp_host))
            {
                creds.smtp_host = provider switch
                {
                    "microsoft365" => "smtp.office365.com",
                    "smtp" => creds.smtp_host,
                    _ => "smtp.gmail.com",
                };
            }
            if (creds.smtp_port <= 0) creds.smtp_port = 587;
            if (string.IsNullOrWhiteSpace(creds.smtp_tls_mode)) creds.smtp_tls_mode = "starttls";
            if (string.IsNullOrWhiteSpace(creds.smtp_username)) creds.smtp_username = creds.email_address;

            creds.imap_host = provider switch
            {
                "microsoft365" => "outlook.office365.com",
                "smtp" => InferImapHost(creds.smtp_host),
                _ => "imap.gmail.com",
            };
            creds.imap_port = 993;
        }

        private static string InferImapHost(string smtpHost)
        {
            var host = (smtpHost ?? "").Trim().ToLowerInvariant();
            if (host.StartsWith("smtp.")) return "imap." + host[5..];
            if (host.Contains("gmail")) return "imap.gmail.com";
            if (host.Contains("office365") || host.Contains("outlook")) return "outlook.office365.com";
            return host;
        }

        private async Task<string> LoadSmtpPassword(IDb db, long integrationId)
        {
            string encrypted = "";
            string sql = @"
                SELECT encrypted_value
                FROM integration_secrets
                WHERE integration_id = @integration_id AND secret_type = @secret_type
                LIMIT 1;";
            using var command = db.GetCommand(sql);
            db.AddParameter(command, "integration_id", DbTypes.Types.Long).Value = integrationId;
            db.AddParameter(command, "secret_type", DbTypes.Types.String).Value = IntegrationSecretTypes.SmtpPassword;
            using var reader = await db.Execute(command);
            if (await reader.ReadAsync())
            {
                encrypted = reader["encrypted_value"]?.ToString() ?? "";
            }
            if (string.IsNullOrWhiteSpace(encrypted)) return "";
            try
            {
                return _secretProtector.Decrypt(encrypted);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to decrypt SMTP password for integration {IntegrationId}", integrationId);
                return "";
            }
        }

        private static SecureSocketOptions ResolveSecureSocketOptions(string tlsMode, int port)
        {
            var mode = (tlsMode ?? "starttls").Trim().ToLowerInvariant();
            return mode switch
            {
                "none" => SecureSocketOptions.None,
                "ssl" => SecureSocketOptions.SslOnConnect,
                _ => port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls,
            };
        }

        public async Task EnsureSchema(IDb db)
        {
            // Idempotent bootstrap so local/dev works without manually running SQL.
            string sql = @"
CREATE TABLE IF NOT EXISTS email_campaigns (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    integration_id BIGINT NULL,
    name VARCHAR(200) NOT NULL DEFAULT '',
    subject VARCHAR(500) NOT NULL DEFAULT '',
    body_text TEXT NOT NULL DEFAULT '',
    body_html TEXT NOT NULL DEFAULT '',
    status VARCHAR(40) NOT NULL DEFAULT 'draft',
    audience_mode VARCHAR(40) NOT NULL DEFAULT 'leads_with_email',
    selected_count INT NOT NULL DEFAULT 0,
    sent_count INT NOT NULL DEFAULT 0,
    failed_count INT NOT NULL DEFAULT 0,
    last_error TEXT NOT NULL DEFAULT '',
    version INT NOT NULL DEFAULT 1,
    created_by BIGINT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    sent_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS idx_email_campaigns_org ON email_campaigns (organisation_id, created_at DESC);

CREATE TABLE IF NOT EXISTS email_campaign_recipients (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    campaign_id BIGINT NOT NULL REFERENCES email_campaigns(id) ON DELETE CASCADE,
    enquiry_id BIGINT NULL,
    display_name VARCHAR(200) NOT NULL DEFAULT '',
    email_address VARCHAR(255) NOT NULL,
    delivery_status VARCHAR(40) NOT NULL DEFAULT 'pending',
    error_message TEXT NOT NULL DEFAULT '',
    provider_message_id VARCHAR(255) NOT NULL DEFAULT '',
    sent_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_email_campaign_recipients_campaign
    ON email_campaign_recipients (campaign_id, delivery_status);

CREATE TABLE IF NOT EXISTS email_messages (
    id BIGSERIAL PRIMARY KEY,
    organisation_id BIGINT NOT NULL,
    integration_id BIGINT NULL,
    direction VARCHAR(20) NOT NULL DEFAULT 'inbound',
    provider_message_id VARCHAR(255) NOT NULL DEFAULT '',
    thread_key VARCHAR(255) NOT NULL DEFAULT '',
    from_address VARCHAR(255) NOT NULL DEFAULT '',
    to_address VARCHAR(255) NOT NULL DEFAULT '',
    subject VARCHAR(500) NOT NULL DEFAULT '',
    body_text TEXT NOT NULL DEFAULT '',
    body_preview VARCHAR(500) NOT NULL DEFAULT '',
    received_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_email_messages_org
    ON email_messages (organisation_id, received_at DESC NULLS LAST, created_at DESC);
";
            using var command = db.GetCommand(sql);
            await db.ExecuteNonQuery(command);
        }

        private static EmailMessageDto MapMessage(DbDataReader reader)
        {
            return new EmailMessageDto
            {
                id = Convert.ToInt64(reader["id"]),
                organisation_id = Convert.ToInt64(reader["organisation_id"]),
                integration_id = reader["integration_id"] == DBNull.Value ? null : Convert.ToInt64(reader["integration_id"]),
                direction = reader["direction"]?.ToString() ?? "inbound",
                provider_message_id = reader["provider_message_id"]?.ToString() ?? "",
                from_address = reader["from_address"]?.ToString() ?? "",
                to_address = reader["to_address"]?.ToString() ?? "",
                subject = reader["subject"]?.ToString() ?? "",
                body_preview = reader["body_preview"]?.ToString() ?? "",
                body_text = reader["body_text"]?.ToString() ?? "",
                received_at = reader["received_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["received_at"]),
                created_at = reader["created_at"] == DBNull.Value ? DateTime.UtcNow : Convert.ToDateTime(reader["created_at"]),
            };
        }

        private static bool HasColumn(DbDataReader reader, string name)
        {
            for (var i = 0; i < reader.FieldCount; i++)
            {
                if (string.Equals(reader.GetName(i), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string StripHtml(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            var sb = new StringBuilder(html.Length);
            bool inside = false;
            foreach (var ch in html)
            {
                if (ch == '<') { inside = true; continue; }
                if (ch == '>') { inside = false; continue; }
                if (!inside) sb.Append(ch);
            }
            return System.Net.WebUtility.HtmlDecode(sb.ToString());
        }

        private static string Truncate(string value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..max];

        private long RequireOrg()
        {
            try
            {
                var ctx = _requestState.usercontext;
                if (ctx != null && ctx.organisationid > 0) return ctx.organisationid;
            }
            catch { /* ignore */ }
            throw new Exception("Organisation is required.");
        }
    }
}
