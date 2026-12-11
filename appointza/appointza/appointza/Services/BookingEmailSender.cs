using appointza.Utils;
using Microsoft.Extensions.Options;

namespace appointza.Services
{
    /// <summary>
    /// Sends transactional booking emails via org SMTP, falling back to platform SMTP.
    /// Always fire-and-forget: booking flows must not fail when email fails.
    /// </summary>
    public class BookingEmailSender : IBookingEmailSender
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BookingEmailSender> _logger;

        public BookingEmailSender(
            IServiceScopeFactory scopeFactory,
            ILogger<BookingEmailSender> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public void QueueAppointmentBooked(BookingEmailPayload payload) =>
            Enqueue(payload, isCancel: false, kind: "appointment", adminEmail: null);

        public void QueueAppointmentCancelled(BookingEmailPayload payload) =>
            Enqueue(payload, isCancel: true, kind: "appointment", adminEmail: null);

        public void QueueStayBooked(BookingEmailPayload payload, string? adminEmail = null) =>
            Enqueue(payload, isCancel: false, kind: "stay", adminEmail: adminEmail);

        public void QueueStayCancelled(BookingEmailPayload payload) =>
            Enqueue(payload, isCancel: true, kind: "stay", adminEmail: null);

        private void Enqueue(BookingEmailPayload payload, bool isCancel, string kind, string? adminEmail)
        {
            if (payload == null || payload.OrganisationId <= 0) return;
            var to = (payload.ToEmail ?? "").Trim();
            if (string.IsNullOrWhiteSpace(to) && string.IsNullOrWhiteSpace(adminEmail)) return;

            var snapshot = Clone(payload);
            var admin = (adminEmail ?? "").Trim();

            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<BookingEmailDispatcher>();
                    if (!string.IsNullOrWhiteSpace(to))
                    {
                        await dispatcher.SendAsync(snapshot, isCancel, kind, isAdminCopy: false);
                    }
                    if (!string.IsNullOrWhiteSpace(admin)
                        && !string.Equals(admin, to, StringComparison.OrdinalIgnoreCase))
                    {
                        var adminPayload = Clone(snapshot);
                        adminPayload.ToEmail = admin;
                        await dispatcher.SendAsync(adminPayload, isCancel, kind, isAdminCopy: true);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Booking email failed for org {OrgId} ref {Ref} kind {Kind} cancel={Cancel}",
                        snapshot.OrganisationId,
                        snapshot.Reference,
                        kind,
                        isCancel);
                }
            });
        }

        private static BookingEmailPayload Clone(BookingEmailPayload src) => new()
        {
            OrganisationId = src.OrganisationId,
            OrganisationName = src.OrganisationName ?? "",
            ToEmail = src.ToEmail ?? "",
            GuestName = src.GuestName ?? "",
            Reference = src.Reference ?? "",
            DatesSummary = src.DatesSummary ?? "",
            Amount = src.Amount,
            LocationName = src.LocationName ?? "",
        };
    }

    /// <summary>
    /// Scoped worker that performs the actual SMTP send + outbound log.
    /// Resolved inside a fresh DI scope from <see cref="BookingEmailSender"/>.
    /// </summary>
    public class BookingEmailDispatcher
    {
        private readonly OrganisationEmailMailService _orgMail;
        private readonly IDbProvider _dbProvider;
        private readonly IConfiguration _config;
        private readonly IOptions<ApplicationEnvironment> _appEnv;
        private readonly ILogger<BookingEmailDispatcher> _logger;

        public BookingEmailDispatcher(
            OrganisationEmailMailService orgMail,
            IDbProvider dbProvider,
            IConfiguration config,
            IOptions<ApplicationEnvironment> appEnv,
            ILogger<BookingEmailDispatcher> logger)
        {
            _orgMail = orgMail;
            _dbProvider = dbProvider;
            _config = config;
            _appEnv = appEnv;
            _logger = logger;
        }

        public async Task SendAsync(
            BookingEmailPayload payload,
            bool isCancel,
            string kind,
            bool isAdminCopy)
        {
            var to = (payload.ToEmail ?? "").Trim();
            if (string.IsNullOrWhiteSpace(to)) return;

            var orgName = string.IsNullOrWhiteSpace(payload.OrganisationName)
                ? "Appointza"
                : payload.OrganisationName.Trim();
            var guest = string.IsNullOrWhiteSpace(payload.GuestName) ? "Guest" : payload.GuestName.Trim();
            var reference = string.IsNullOrWhiteSpace(payload.Reference) ? "—" : payload.Reference.Trim();
            var dates = string.IsNullOrWhiteSpace(payload.DatesSummary) ? "—" : payload.DatesSummary.Trim();
            var amountText = payload.Amount > 0 ? $"₹{payload.Amount:0.##}" : "—";
            var kindLabel = kind == "stay" ? "stay" : "appointment";
            var subject = isCancel
                ? $"{orgName}: {kindLabel} cancelled · {reference}"
                : $"{orgName}: {kindLabel} confirmed · {reference}";
            if (isAdminCopy)
            {
                subject = $"[Admin] {subject}";
            }

            var textBody = BuildTextBody(orgName, guest, reference, dates, amountText, kindLabel, isCancel, isAdminCopy, payload.LocationName);
            var htmlBody = BuildHtmlBody(orgName, guest, reference, dates, amountText, kindLabel, isCancel, isAdminCopy, payload.LocationName);

            long integrationId = 0;
            string fromEmail = "";
            bool sent = false;

            try
            {
                var creds = await _orgMail.ResolveCredentials(payload.OrganisationId);
                if (!string.IsNullOrWhiteSpace(creds.smtp_host) && !string.IsNullOrWhiteSpace(creds.smtp_password))
                {
                    await _orgMail.SendWithCredentialsAsync(creds, to, subject, textBody, htmlBody);
                    integrationId = creds.integration_id;
                    fromEmail = creds.email_address ?? "";
                    sent = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Org SMTP unavailable for org {OrgId}; trying platform SMTP", payload.OrganisationId);
            }

            if (!sent)
            {
                sent = await TrySendPlatformSmtpAsync(to, subject, htmlBody, textBody);
                fromEmail = GetPlatformFromEmail();
            }

            if (!sent)
            {
                _logger.LogInformation(
                    "No SMTP configured for booking email org={OrgId} to={To} ref={Ref}",
                    payload.OrganisationId,
                    to,
                    reference);
                return;
            }

            try
            {
                using var db = await _dbProvider.GetDb();
                await db.Connect();
                await _orgMail.EnsureSchema(db);
                await _orgMail.LogOutboundAsync(
                    db,
                    payload.OrganisationId,
                    integrationId,
                    to,
                    subject,
                    textBody,
                    providerMessageId: "",
                    fromEmail: fromEmail);
            }
            catch (Exception logEx)
            {
                _logger.LogWarning(logEx, "Failed to log outbound booking email for org {OrgId}", payload.OrganisationId);
            }
        }

        private async Task<bool> TrySendPlatformSmtpAsync(
            string toEmail,
            string subject,
            string htmlBody,
            string textBody)
        {
            var host = FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:SmtpHost"],
                _appEnv.Value?.PlatformEmail?.SmtpHost,
                _config["Email:SmtpHost"]);
            var username = FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:Username"],
                _appEnv.Value?.PlatformEmail?.Username,
                _config["Email:Username"]);
            var password = FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:Password"],
                _appEnv.Value?.PlatformEmail?.Password,
                _config["Email:Password"]);
            var fromEmail = GetPlatformFromEmail();
            if (string.IsNullOrWhiteSpace(host)
                || string.IsNullOrWhiteSpace(username)
                || string.IsNullOrWhiteSpace(password)
                || string.IsNullOrWhiteSpace(fromEmail))
            {
                return false;
            }

            var portRaw = FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:Port"],
                _appEnv.Value?.PlatformEmail?.Port > 0 ? _appEnv.Value.PlatformEmail.Port.ToString() : null,
                _config["Email:Port"]);
            int port = int.TryParse(portRaw, out var parsed) ? parsed : 587;
            bool enableSsl = !string.Equals(
                FirstNonEmpty(
                    _config["ApplicationSettings:PlatformEmail:EnableSsl"],
                    _appEnv.Value?.PlatformEmail?.EnableSsl == false ? "false" : null,
                    _config["Email:EnableSsl"]),
                "false",
                StringComparison.OrdinalIgnoreCase);
            var fromName = FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:FromName"],
                _appEnv.Value?.PlatformEmail?.FromName,
                _config["Email:FromName"],
                "Appointza") ?? "Appointza";

            using var message = new System.Net.Mail.MailMessage
            {
                From = new System.Net.Mail.MailAddress(fromEmail, fromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true,
            };
            message.To.Add(toEmail);
            if (!string.IsNullOrWhiteSpace(textBody))
            {
                message.AlternateViews.Add(
                    System.Net.Mail.AlternateView.CreateAlternateViewFromString(textBody, null, "text/plain"));
            }

            using var client = new System.Net.Mail.SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                Credentials = new System.Net.NetworkCredential(username, password),
                DeliveryMethod = System.Net.Mail.SmtpDeliveryMethod.Network,
            };
            await client.SendMailAsync(message);
            return true;
        }

        private string GetPlatformFromEmail() =>
            FirstNonEmpty(
                _config["ApplicationSettings:PlatformEmail:FromEmail"],
                _appEnv.Value?.PlatformEmail?.FromEmail,
                _config["Email:FromEmail"]) ?? "";

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            }
            return null;
        }

        private static string BuildTextBody(
            string orgName,
            string guest,
            string reference,
            string dates,
            string amount,
            string kindLabel,
            bool isCancel,
            bool isAdminCopy,
            string locationName)
        {
            var action = isCancel ? "cancelled" : "confirmed";
            var audience = isAdminCopy ? "Admin notice" : $"Hi {guest}";
            var loc = string.IsNullOrWhiteSpace(locationName) ? "" : $"\nLocation: {locationName}";
            return $"{audience},\n\nYour {kindLabel} with {orgName} was {action}.\n\nReference: {reference}\nDates: {dates}\nAmount: {amount}{loc}\n\n— Appointza";
        }

        private static string BuildHtmlBody(
            string orgName,
            string guest,
            string reference,
            string dates,
            string amount,
            string kindLabel,
            bool isCancel,
            bool isAdminCopy,
            string locationName)
        {
            var action = isCancel ? "cancelled" : "confirmed";
            var heading = isAdminCopy
                ? $"Admin: {kindLabel} {action}"
                : $"{char.ToUpperInvariant(kindLabel[0])}{kindLabel[1..]} {action}";
            var locRow = string.IsNullOrWhiteSpace(locationName)
                ? ""
                : $"<tr><td style=\"padding:4px 0;color:#64748b\">Location</td><td style=\"padding:4px 0;font-weight:600\">{System.Net.WebUtility.HtmlEncode(locationName)}</td></tr>";
            return $@"
<div style=""font-family:Segoe UI,Arial,sans-serif;color:#0f172a;line-height:1.5"">
  <p>{(isAdminCopy ? "Admin notice" : $"Hi {System.Net.WebUtility.HtmlEncode(guest)}")},</p>
  <h2 style=""font-size:18px;margin:12px 0"">{System.Net.WebUtility.HtmlEncode(heading)}</h2>
  <p>Your {kindLabel} with <strong>{System.Net.WebUtility.HtmlEncode(orgName)}</strong> was {action}.</p>
  <table style=""border-collapse:collapse;margin-top:12px"">
    <tr><td style=""padding:4px 0;color:#64748b"">Reference</td><td style=""padding:4px 0;font-weight:600"">{System.Net.WebUtility.HtmlEncode(reference)}</td></tr>
    <tr><td style=""padding:4px 0;color:#64748b"">Dates</td><td style=""padding:4px 0;font-weight:600"">{System.Net.WebUtility.HtmlEncode(dates)}</td></tr>
    <tr><td style=""padding:4px 0;color:#64748b"">Amount</td><td style=""padding:4px 0;font-weight:600"">{System.Net.WebUtility.HtmlEncode(amount)}</td></tr>
    {locRow}
  </table>
  <p style=""margin-top:20px;color:#64748b;font-size:12px"">— Appointza</p>
</div>";
        }
    }
}
