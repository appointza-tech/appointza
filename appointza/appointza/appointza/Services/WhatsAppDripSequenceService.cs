using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using appointza.Models;
using appointza.Utils;

namespace appointza.Services
{
    public class WhatsAppDripSequenceService
    {
        private static readonly Regex PlaceholderRegex = new(@"\{\{(\d+)\}\}", RegexOptions.Compiled);

        private readonly IDbProvider _dbProvider;
        private readonly RequestState _requestState;
        private readonly WhatsAppCloudApiClient _cloudApi;
        private readonly SecretProtector _secretProtector;
        private readonly WhatsAppOutboundGuard _outboundGuard;
        private readonly WhatsAppCampaignWorkerOptions _options;
        private readonly ILogger<WhatsAppDripSequenceService> _logger;
        private readonly string _workerId;

        public WhatsAppDripSequenceService(
            IDbProvider dbProvider,
            RequestState requestState,
            WhatsAppCloudApiClient cloudApi,
            SecretProtector secretProtector,
            WhatsAppOutboundGuard outboundGuard,
            Microsoft.Extensions.Options.IOptions<ApplicationEnvironment> settings,
            ILogger<WhatsAppDripSequenceService> logger)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
            _cloudApi = cloudApi;
            _secretProtector = secretProtector;
            _outboundGuard = outboundGuard;
            _options = settings.Value.whatsapp?.campaign_worker ?? new WhatsAppCampaignWorkerOptions();
            _logger = logger;
            var id = $"{Environment.MachineName}-drip-{Guid.NewGuid():N}";
            _workerId = id.Length <= 48 ? id : id[..48];
        }

        public async Task<List<WhatsAppDripSequenceDto>> Select(WhatsAppDripSequenceSelectReq req)
        {
            var orgId = RequireOrg();
            var limit = req.limit <= 0 ? 50 : Math.Min(req.limit, 200);
            var offset = Math.Max(0, req.offset);
            var search = (req.search ?? "").Trim();
            var status = (req.status ?? "").Trim();

            try
            {
                using var db = await _dbProvider.GetDb();
                await db.Connect();

                var sql = @"
                    SELECT s.*, wc.business_phone,
                           (SELECT COUNT(*)::int FROM whatsapp_drip_enrollments e
                            WHERE e.sequence_id = s.id AND e.status = @active_enrollment) AS active_enrollment_count
                    FROM whatsapp_drip_sequences s
                    LEFT JOIN whatsapp_connections wc ON wc.id = s.whatsapp_connection_id
                    WHERE s.organisation_id = @organisation_id";
                if (!string.IsNullOrEmpty(status)) sql += " AND s.status = @status";
                if (!string.IsNullOrEmpty(search)) sql += " AND s.name ILIKE @search";
                sql += " ORDER BY s.created_at DESC, s.id DESC LIMIT @limit OFFSET @offset;";

                using var command = db.GetCommand(sql);
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(command, "active_enrollment", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
                db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
                db.AddParameter(command, "offset", DbTypes.Types.Integer).Value = offset;
                if (!string.IsNullOrEmpty(status))
                    db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
                if (!string.IsNullOrEmpty(search))
                    db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

                var list = new List<WhatsAppDripSequenceDto>();
                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    var dto = ReadSequence(reader);
                    dto.steps = await LoadSteps(db, dto.id);
                    list.Add(dto);
                }
                return list;
            }
            catch (Exception ex) when (IsMissingDripSchema(ex))
            {
                _logger.LogWarning(
                    "WhatsApp drip tables missing — run Database/whatsapp_crm_drip_sequences.sql. Returning empty list.");
                return new List<WhatsAppDripSequenceDto>();
            }
        }

        public async Task<WhatsAppDripSequenceDto?> GetById(long id)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var seq = await LoadSequence(db, orgId, id);
            if (seq == null) return null;
            seq.steps = await LoadSteps(db, id);
            return seq;
        }

        public async Task<WhatsAppDripSequenceDto> Create(WhatsAppDripSequenceUpsertReq req)
        {
            var orgId = RequireOrg();
            ValidateUpsert(req);
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureConnectionOwned(db, orgId, req.whatsapp_connection_id);
            await ValidateSteps(db, orgId, req.whatsapp_connection_id, req.steps ?? new List<WhatsAppDripSequenceStepUpsert>());

            var now = DateTime.UtcNow;
            long id;
            using (var command = db.GetCommand(@"
                INSERT INTO whatsapp_drip_sequences (
                    organisation_id, whatsapp_connection_id, name, status, category,
                    daily_send_limit, created_at, updated_at
                ) VALUES (
                    @organisation_id, @whatsapp_connection_id, @name, @status, @category,
                    @daily_send_limit, @now, @now
                ) RETURNING id;"))
            {
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = req.whatsapp_connection_id;
                db.AddParameter(command, "name", DbTypes.Types.String).Value = req.name.Trim();
                db.AddParameter(command, "status", DbTypes.Types.String).Value = NormalizeSequenceStatus(req.status);
                db.AddParameter(command, "category", DbTypes.Types.String).Value = NormalizeCategory(req.category);
                db.AddParameter(command, "daily_send_limit", DbTypes.Types.Integer).Value = Math.Clamp(req.daily_send_limit <= 0 ? 40 : req.daily_send_limit, 1, 5000);
                db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = now;
                using var idReader = await db.Execute(command);
                if (!await idReader.ReadAsync()) throw new Exception("Could not create drip sequence.");
                id = Convert.ToInt64(idReader["id"]);
            }

            await ReplaceSteps(db, id, req.steps ?? new List<WhatsAppDripSequenceStepUpsert>());
            var created = (await LoadSequence(db, orgId, id))!;
            created.steps = await LoadSteps(db, id);
            return created;
        }

        public async Task<WhatsAppDripSequenceDto> Update(long id, WhatsAppDripSequenceUpsertReq req)
        {
            var orgId = RequireOrg();
            ValidateUpsert(req);
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var existing = await LoadSequence(db, orgId, id) ?? throw new Exception("Drip sequence not found.");
            await EnsureConnectionOwned(db, orgId, req.whatsapp_connection_id);
            await ValidateSteps(db, orgId, req.whatsapp_connection_id, req.steps ?? new List<WhatsAppDripSequenceStepUpsert>());

            var now = DateTime.UtcNow;
            using (var command = db.GetCommand(@"
                UPDATE whatsapp_drip_sequences
                SET whatsapp_connection_id = @whatsapp_connection_id,
                    name = @name,
                    status = @status,
                    category = @category,
                    daily_send_limit = @daily_send_limit,
                    updated_at = @now
                WHERE id = @id AND organisation_id = @organisation_id;"))
            {
                db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = req.whatsapp_connection_id;
                db.AddParameter(command, "name", DbTypes.Types.String).Value = req.name.Trim();
                db.AddParameter(command, "status", DbTypes.Types.String).Value = NormalizeSequenceStatus(req.status);
                db.AddParameter(command, "category", DbTypes.Types.String).Value = NormalizeCategory(req.category);
                db.AddParameter(command, "daily_send_limit", DbTypes.Types.Integer).Value = Math.Clamp(req.daily_send_limit <= 0 ? 40 : req.daily_send_limit, 1, 5000);
                db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = now;
                await db.ExecuteNonQuery(command);
            }

            if (req.steps != null && req.steps.Count > 0)
            {
                if (!string.Equals(existing.status, WhatsAppDripSequenceStatuses.Draft, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(existing.status, WhatsAppDripSequenceStatuses.Paused, StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception("Steps can only be changed while the sequence is draft or paused.");
                }
                await ReplaceSteps(db, id, req.steps);
            }

            var updated = await LoadSequence(db, orgId, id) ?? throw new Exception("Update failed.");
            updated.steps = await LoadSteps(db, id);
            return updated;
        }

        public async Task<WhatsAppDripSequenceDto> Pause(long id)
        {
            return await SetSequenceStatus(id, WhatsAppDripSequenceStatuses.Paused);
        }

        public async Task<WhatsAppDripSequenceDto> Resume(long id)
        {
            return await SetSequenceStatus(id, WhatsAppDripSequenceStatuses.Active);
        }

        public async Task<WhatsAppDripEnrollResult> EnrollLeads(long sequenceId, WhatsAppDripEnrollLeadsReq req)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var seq = await LoadSequence(db, orgId, sequenceId) ?? throw new Exception("Drip sequence not found.");
            if (!string.Equals(seq.status, WhatsAppDripSequenceStatuses.Active, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("Sequence must be active before enrolling leads.");
            }
            if (seq.steps == null || seq.steps.Count == 0)
            {
                seq.steps = await LoadSteps(db, sequenceId);
            }
            if (seq.steps.Count == 0) throw new Exception("Sequence has no steps.");

            var candidates = await ResolveEnrollCandidates(db, orgId, req);
            var result = new WhatsAppDripEnrollResult();
            var now = DateTime.UtcNow;
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var c in candidates)
            {
                var phone = NormalizePhone(c.phone);
                if (string.IsNullOrEmpty(phone) || phone.Length < 10)
                {
                    result.skipped_count++;
                    Bump(result.skip_reasons, "invalid_phone");
                    continue;
                }
                if (!seen.Add(phone))
                {
                    result.skipped_count++;
                    Bump(result.skip_reasons, "duplicate");
                    continue;
                }

                var consent = await GetConsentStatus(db, orgId, phone, seq.category);
                if (consent == WhatsAppConsentStatuses.OptedOut)
                {
                    result.skipped_count++;
                    Bump(result.skip_reasons, "opted_out");
                    continue;
                }
                if (IsMarketing(seq.category) && consent != WhatsAppConsentStatuses.OptedIn)
                {
                    result.skipped_count++;
                    Bump(result.skip_reasons, "missing_consent");
                    continue;
                }

                var leadId = c.lead_id ?? c.enquiry_id;
                using (var exists = db.GetCommand(@"
                    SELECT 1 FROM whatsapp_drip_enrollments
                    WHERE sequence_id = @sequence_id AND phone_normalized = @phone_normalized
                    LIMIT 1;"))
                {
                    db.AddParameter(exists, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
                    db.AddParameter(exists, "phone_normalized", DbTypes.Types.String).Value = phone;
                    using var existsReader = await db.Execute(exists);
                    if (await existsReader.ReadAsync())
                    {
                        result.skipped_count++;
                        Bump(result.skip_reasons, "already_enrolled");
                        continue;
                    }
                }

                try
                {
                    using var command = db.GetCommand(@"
                        INSERT INTO whatsapp_drip_enrollments (
                            sequence_id, organisation_id, lead_id, enquiry_id,
                            display_name, phone_normalized, current_step, next_send_at,
                            status, created_at, updated_at
                        ) VALUES (
                            @sequence_id, @organisation_id, @lead_id, @enquiry_id,
                            @display_name, @phone_normalized, 0, @next_send_at,
                            @status, @now, @now
                        );");
                    db.AddParameter(command, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
                    db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                    db.AddParameter(command, "lead_id", DbTypes.Types.Long).Value =
                        leadId is > 0 ? leadId.Value : DBNull.Value;
                    db.AddParameter(command, "enquiry_id", DbTypes.Types.Long).Value =
                        c.enquiry_id is > 0 ? c.enquiry_id.Value :
                        leadId is > 0 ? leadId.Value : DBNull.Value;
                    db.AddParameter(command, "display_name", DbTypes.Types.String).Value = Truncate(c.display_name, 200);
                    db.AddParameter(command, "phone_normalized", DbTypes.Types.String).Value = phone;
                    db.AddParameter(command, "next_send_at", DbTypes.Types.DateTime).Value = now;
                    db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
                    db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = now;
                    await db.ExecuteNonQuery(command);
                    result.enrolled_count++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Drip enroll failed for phone {Phone}", phone);
                    result.skipped_count++;
                    Bump(result.skip_reasons, "error");
                }
            }

            return result;
        }

        public async Task CancelEnrollment(long enrollmentId)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET status = @cancelled,
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE id = @id AND organisation_id = @organisation_id
                  AND status = @active;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "cancelled", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Cancelled;
            db.AddParameter(command, "active", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        /// <summary>Called from inbound WhatsApp webhook (any reply stops active drips for that phone).</summary>
        public async Task MarkEnrollmentsOnInboundAsync(
            IDb db,
            long organisationId,
            string phoneNormalized,
            bool isStopKeyword)
        {
            phoneNormalized = NormalizePhone(phoneNormalized);
            if (string.IsNullOrEmpty(phoneNormalized)) return;

            var status = WhatsAppDripEnrollmentInboundRules.StatusForInbound(isStopKeyword);
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET status = @status,
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE organisation_id = @organisation_id
                  AND phone_normalized = @phone_normalized
                  AND status = @active;");
            db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "phone_normalized", DbTypes.Types.String).Value = phoneNormalized;
            db.AddParameter(command, "active", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        public async Task ProcessCycleAsync(CancellationToken cancellationToken)
        {
            if (!await _outboundGuard.IsOutboundEnabledAsync(cancellationToken)) return;

            var batch = Math.Clamp(_options.recipient_batch_size <= 0 ? 10 : _options.recipient_batch_size, 1, 50);
            var delayMs = Math.Max(0, _options.send_delay_ms);

            try
            {
                using var db = await _dbProvider.GetDb();
                await db.Connect();

                await RecoverExpiredEnrollmentLeases(db);
                var claimed = await ClaimDueEnrollments(db, batch, cancellationToken);
                foreach (var enrollmentId in claimed)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    try
                    {
                        await DispatchEnrollmentStep(db, enrollmentId, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Drip enrollment {EnrollmentId} dispatch failed", enrollmentId);
                        await ReleaseEnrollmentLease(db, enrollmentId, failed: true, error: Truncate(ex.Message, 400));
                    }

                    if (delayMs > 0)
                    {
                        try { await Task.Delay(delayMs, cancellationToken); }
                        catch (OperationCanceledException) { break; }
                    }
                }
            }
            catch (Exception ex) when (IsMissingDripSchema(ex))
            {
                _logger.LogWarning(
                    "WhatsApp drip tables are missing — run Database/whatsapp_crm_drip_sequences.sql. Skipping cycle.");
            }
        }

        private static bool IsMissingDripSchema(Exception ex)
        {
            var msg = ex.Message ?? "";
            return msg.Contains("whatsapp_drip_", StringComparison.OrdinalIgnoreCase)
                && (msg.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("42P01", StringComparison.OrdinalIgnoreCase));
        }

        private async Task DispatchEnrollmentStep(IDb db, long enrollmentId, CancellationToken cancellationToken)
        {
            var enrollment = await LoadEnrollment(db, enrollmentId);
            if (enrollment == null)
            {
                return;
            }
            if (WhatsAppDripEnrollmentInboundRules.ShouldStopSending(enrollment.status))
            {
                await ReleaseEnrollmentLease(db, enrollmentId, failed: false, error: "");
                return;
            }

            var seq = await LoadSequence(db, enrollment.organisation_id, enrollment.sequence_id);
            if (seq == null || !string.Equals(seq.status, WhatsAppDripSequenceStatuses.Active, StringComparison.OrdinalIgnoreCase))
            {
                await ReleaseEnrollmentLease(db, enrollmentId, failed: false, error: "");
                return;
            }

            var steps = await LoadSteps(db, seq.id);
            if (enrollment.current_step < 0 || enrollment.current_step >= steps.Count)
            {
                await MarkEnrollmentCompleted(db, enrollmentId);
                return;
            }

            if (await CountSendsToday(db, seq.id) >= Math.Max(1, seq.daily_send_limit))
            {
                await ReleaseEnrollmentLease(db, enrollmentId, failed: false, error: "", deferMinutes: 60);
                return;
            }

            var step = steps[enrollment.current_step];
            var connection = await LoadConnection(db, seq.whatsapp_connection_id, seq.organisation_id);
            if (connection == null || !connection.is_active ||
                connection.status != IntegrationStatuses.Connected ||
                string.IsNullOrWhiteSpace(connection.access_token) ||
                string.IsNullOrWhiteSpace(connection.phone_number_id))
            {
                await MarkEnrollmentFailed(db, enrollmentId, "WhatsApp connection is not active.");
                return;
            }

            WhatsAppTemplateDto template;
            try
            {
                template = await LoadApprovedTemplate(db, seq.organisation_id, seq.whatsapp_connection_id, step.message_template_id);
            }
            catch (Exception ex)
            {
                await MarkEnrollmentFailed(db, enrollmentId, ex.Message);
                return;
            }

            var phone = enrollment.phone_normalized;
            var consent = await GetConsentStatus(db, seq.organisation_id, phone, seq.category);
            if (consent == WhatsAppConsentStatuses.OptedOut)
            {
                await SetEnrollmentStatus(db, enrollmentId, WhatsAppDripEnrollmentStatuses.OptedOut);
                return;
            }
            if (IsMarketing(seq.category) && consent != WhatsAppConsentStatuses.OptedIn)
            {
                await MarkEnrollmentFailed(db, enrollmentId, "Marketing consent is required.");
                return;
            }

            var mappings = WhatsAppTemplateMappingHelper.PreferTemplateThenSaved(
                DeserializeMappings(step.variable_mapping_json),
                template.variable_mappings_json,
                template.components_json,
                template.content);
            var orgName = await GetOrganisationName(db, seq.organisation_id);
            var enquiryContext = await LoadEnquiryContext(db, enrollment.enquiry_id ?? enrollment.lead_id);
            var vars = ResolveVariables(mappings, enrollment.display_name, phone, orgName, enquiryContext);
            var (headerParams, bodyParams, unresolved) = BuildTemplateParameters(template.components_json, vars, mappings);
            if (unresolved.Count > 0)
            {
                await MarkEnrollmentFailed(db, enrollmentId,
                    "Required template variables unresolved: " + string.Join(", ", unresolved));
                return;
            }

            WhatsAppCloudSendResult send;
            try
            {
                send = await _cloudApi.SendTemplateAsync(
                    connection.phone_number_id,
                    connection.access_token,
                    phone,
                    template.template_name,
                    template.language_code,
                    bodyParams,
                    headerParams,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                await ReleaseEnrollmentLease(db, enrollmentId, failed: false, error: "cancelled");
                throw;
            }

            if (!send.success || string.IsNullOrWhiteSpace(send.provider_message_id))
            {
                var msg = string.IsNullOrWhiteSpace(send.error) ? "Provider rejected send." : send.error;
                if (send.is_transient || send.is_rate_limited)
                {
                    await ReleaseEnrollmentLease(db, enrollmentId, failed: false, error: Truncate(msg, 400), deferMinutes: 15);
                }
                else
                {
                    await MarkEnrollmentFailed(db, enrollmentId, msg);
                }
                return;
            }

            var now = DateTime.UtcNow;
            var nextStep = enrollment.current_step + 1;
            if (nextStep >= steps.Count)
            {
                using var done = db.GetCommand(@"
                    UPDATE whatsapp_drip_enrollments
                    SET current_step = @next_step,
                        status = @completed,
                        last_sent_at = @now,
                        last_error = '',
                        lease_owner = '',
                        lease_until = NULL,
                        updated_at = @now
                    WHERE id = @id;");
                db.AddParameter(done, "id", DbTypes.Types.Long).Value = enrollmentId;
                db.AddParameter(done, "next_step", DbTypes.Types.Integer).Value = nextStep;
                db.AddParameter(done, "completed", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Completed;
                db.AddParameter(done, "now", DbTypes.Types.DateTime).Value = now;
                await db.ExecuteNonQuery(done);
                return;
            }

            var delayDays = Math.Max(0, steps[nextStep].delay_days);
            var nextSend = now.AddDays(delayDays);
            using var advance = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET current_step = @next_step,
                    next_send_at = @next_send_at,
                    last_sent_at = @now,
                    last_error = '',
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE id = @id AND status = @active;");
            db.AddParameter(advance, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(advance, "next_step", DbTypes.Types.Integer).Value = nextStep;
            db.AddParameter(advance, "next_send_at", DbTypes.Types.DateTime).Value = nextSend;
            db.AddParameter(advance, "active", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            db.AddParameter(advance, "now", DbTypes.Types.DateTime).Value = now;
            await db.ExecuteNonQuery(advance);
        }

        private async Task<List<long>> ClaimDueEnrollments(IDb db, int batchSize, CancellationToken cancellationToken)
        {
            var leaseSeconds = Math.Clamp(_options.lease_seconds <= 0 ? 90 : _options.lease_seconds, 30, 600);
            using var command = db.GetCommand(@"
                WITH claimable AS (
                    SELECT e.id
                    FROM whatsapp_drip_enrollments e
                    INNER JOIN whatsapp_drip_sequences s ON s.id = e.sequence_id
                    WHERE e.status = @active
                      AND s.status = @seq_active
                      AND e.next_send_at <= @now
                      AND (e.lease_until IS NULL OR e.lease_until < @now)
                    ORDER BY e.next_send_at ASC, e.id ASC
                    FOR UPDATE OF e SKIP LOCKED
                    LIMIT @batch_size
                )
                UPDATE whatsapp_drip_enrollments e
                SET lease_owner = @owner,
                    lease_until = @lease_until,
                    updated_at = @now
                FROM claimable c
                WHERE e.id = c.id
                RETURNING e.id;");
            db.AddParameter(command, "active", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            db.AddParameter(command, "seq_active", DbTypes.Types.String).Value = WhatsAppDripSequenceStatuses.Active;
            db.AddParameter(command, "batch_size", DbTypes.Types.Integer).Value = batchSize;
            db.AddParameter(command, "owner", DbTypes.Types.String).Value = _workerId;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(command, "lease_until", DbTypes.Types.DateTime).Value = DateTime.UtcNow.AddSeconds(leaseSeconds);

            var ids = new List<long>();
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                cancellationToken.ThrowIfCancellationRequested();
                ids.Add(Convert.ToInt64(reader["id"]));
            }
            return ids;
        }

        private async Task RecoverExpiredEnrollmentLeases(IDb db)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE status = @active
                  AND lease_until IS NOT NULL
                  AND lease_until < @now;");
            db.AddParameter(command, "active", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task ReleaseEnrollmentLease(IDb db, long enrollmentId, bool failed, string error, int deferMinutes = 5)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET lease_owner = '',
                    lease_until = NULL,
                    next_send_at = CASE WHEN @failed THEN next_send_at ELSE @defer_at END,
                    last_error = CASE WHEN @error <> '' THEN @error ELSE last_error END,
                    status = CASE WHEN @failed THEN @failed_status ELSE status END,
                    updated_at = @now
                WHERE id = @id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(command, "failed", DbTypes.Types.Boolean).Value = failed;
            db.AddParameter(command, "error", DbTypes.Types.String).Value = error ?? "";
            db.AddParameter(command, "failed_status", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Failed;
            db.AddParameter(command, "defer_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow.AddMinutes(deferMinutes);
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task MarkEnrollmentFailed(IDb db, long enrollmentId, string error)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET status = @failed,
                    last_error = @error,
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE id = @id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(command, "failed", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Failed;
            db.AddParameter(command, "error", DbTypes.Types.String).Value = Truncate(error, 400);
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task MarkEnrollmentCompleted(IDb db, long enrollmentId)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET status = @completed,
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE id = @id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(command, "completed", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Completed;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task SetEnrollmentStatus(IDb db, long enrollmentId, string status)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_enrollments
                SET status = @status,
                    lease_owner = '',
                    lease_until = NULL,
                    updated_at = @now
                WHERE id = @id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enrollmentId;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task<int> CountSendsToday(IDb db, long sequenceId)
        {
            var dayStart = DateTime.UtcNow.Date;
            using var command = db.GetCommand(@"
                SELECT COUNT(*)::int
                FROM whatsapp_drip_enrollments
                WHERE sequence_id = @sequence_id
                  AND last_sent_at IS NOT NULL
                  AND last_sent_at >= @day_start;");
            db.AddParameter(command, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
            db.AddParameter(command, "day_start", DbTypes.Types.DateTime).Value = dayStart;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return 0;
            return reader[0] == DBNull.Value ? 0 : Convert.ToInt32(reader[0]);
        }

        private async Task<WhatsAppDripSequenceDto> SetSequenceStatus(long id, string status)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            using var command = db.GetCommand(@"
                UPDATE whatsapp_drip_sequences
                SET status = @status, updated_at = @now
                WHERE id = @id AND organisation_id = @organisation_id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
            db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
            var dto = await LoadSequence(db, orgId, id) ?? throw new Exception("Sequence not found.");
            dto.steps = await LoadSteps(db, id);
            return dto;
        }

        private async Task<List<EnrollCandidate>> ResolveEnrollCandidates(
            IDb db, long organisationId, WhatsAppDripEnrollLeadsReq req)
        {
            if (req.leads != null && req.leads.Count > 0)
            {
                return req.leads.Select(l => new EnrollCandidate
                {
                    lead_id = l.lead_id ?? l.enquiry_id,
                    enquiry_id = l.enquiry_id ?? l.lead_id,
                    display_name = l.display_name,
                    phone = l.phone,
                }).ToList();
            }

            var config = req.audience ?? new WhatsAppCampaignAudienceConfig { sources = new List<string> { "lead" } };
            var limit = Math.Clamp(config.limit <= 0 ? 5000 : config.limit, 1, 20000);
            var search = (config.search ?? "").Trim();
            var list = new List<EnrollCandidate>();

            var sql = @"
                SELECT id, COALESCE(NULLIF(owner_name, ''), NULLIF(name, ''), business_name, '') AS display_name, mobile
                FROM enquiries
                WHERE organisation_id = @organisation_id
                  AND is_active = TRUE
                  AND COALESCE(mobile, '') <> ''";
            if (!string.IsNullOrEmpty(config.lead_status))
                sql += " AND status = @lead_status";
            if (!string.IsNullOrEmpty(config.lead_tag))
                sql += " AND tags ILIKE @lead_tag";
            if (!string.IsNullOrEmpty(search))
                sql += " AND (name ILIKE @search OR mobile ILIKE @search OR owner_name ILIKE @search)";
            sql += " LIMIT @limit;";

            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
            if (!string.IsNullOrEmpty(config.lead_status))
                db.AddParameter(command, "lead_status", DbTypes.Types.String).Value = config.lead_status;
            if (!string.IsNullOrEmpty(config.lead_tag))
                db.AddParameter(command, "lead_tag", DbTypes.Types.String).Value = "%" + config.lead_tag + "%";
            if (!string.IsNullOrEmpty(search))
                db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                var id = Convert.ToInt64(reader["id"]);
                list.Add(new EnrollCandidate
                {
                    source_type = "lead",
                    lead_id = id,
                    enquiry_id = id,
                    display_name = reader["display_name"]?.ToString() ?? "",
                    phone = reader["mobile"]?.ToString() ?? "",
                });
            }
            return list;
        }

        private async Task ReplaceSteps(IDb db, long sequenceId, List<WhatsAppDripSequenceStepUpsert> steps)
        {
            using (var del = db.GetCommand("DELETE FROM whatsapp_drip_sequence_steps WHERE sequence_id = @sequence_id;"))
            {
                db.AddParameter(del, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
                await db.Execute(del);
            }

            foreach (var step in steps.OrderBy(s => s.step_index))
            {
                var mappingJson = JsonSerializer.Serialize(step.variable_mapping ?? new List<WhatsAppCampaignVariableMap>());
                using var command = db.GetCommand(@"
                    INSERT INTO whatsapp_drip_sequence_steps (
                        sequence_id, step_index, delay_days, message_template_id, variable_mapping_json
                    ) VALUES (
                        @sequence_id, @step_index, @delay_days, @message_template_id, @variable_mapping_json
                    );");
                db.AddParameter(command, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
                db.AddParameter(command, "step_index", DbTypes.Types.Integer).Value = step.step_index;
                db.AddParameter(command, "delay_days", DbTypes.Types.Integer).Value = Math.Max(0, step.delay_days);
                db.AddParameter(command, "message_template_id", DbTypes.Types.Long).Value = step.message_template_id;
                db.AddParameter(command, "variable_mapping_json", DbTypes.Types.String).Value = mappingJson;
                await db.Execute(command);
            }
        }

        private async Task ValidateSteps(
            IDb db, long orgId, long connectionId, List<WhatsAppDripSequenceStepUpsert> steps)
        {
            if (steps.Count == 0) throw new Exception("At least one step is required.");
            foreach (var step in steps)
            {
                if (step.message_template_id <= 0) throw new Exception("Each step requires an approved template.");
                await LoadApprovedTemplate(db, orgId, connectionId, step.message_template_id);
            }
        }

        private async Task<List<WhatsAppDripSequenceStepDto>> LoadSteps(IDb db, long sequenceId)
        {
            using var command = db.GetCommand(@"
                SELECT st.*, t.template_name, t.status AS template_status
                FROM whatsapp_drip_sequence_steps st
                LEFT JOIN message_templates t ON t.id = st.message_template_id
                WHERE st.sequence_id = @sequence_id
                ORDER BY st.step_index ASC;");
            db.AddParameter(command, "sequence_id", DbTypes.Types.Long).Value = sequenceId;
            var list = new List<WhatsAppDripSequenceStepDto>();
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                list.Add(new WhatsAppDripSequenceStepDto
                {
                    id = Convert.ToInt64(reader["id"]),
                    step_index = Convert.ToInt32(reader["step_index"]),
                    delay_days = Convert.ToInt32(reader["delay_days"]),
                    message_template_id = Convert.ToInt64(reader["message_template_id"]),
                    variable_mapping_json = reader["variable_mapping_json"]?.ToString() ?? "[]",
                    template_name = reader["template_name"]?.ToString() ?? "",
                    template_status = reader["template_status"]?.ToString() ?? "",
                });
            }
            return list;
        }

        private async Task<WhatsAppDripSequenceDto?> LoadSequence(IDb db, long orgId, long id)
        {
            using var command = db.GetCommand(@"
                SELECT s.*, wc.business_phone,
                       (SELECT COUNT(*)::int FROM whatsapp_drip_enrollments e
                        WHERE e.sequence_id = s.id AND e.status = @active_enrollment) AS active_enrollment_count
                FROM whatsapp_drip_sequences s
                LEFT JOIN whatsapp_connections wc ON wc.id = s.whatsapp_connection_id
                WHERE s.id = @id AND s.organisation_id = @organisation_id
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "active_enrollment", DbTypes.Types.String).Value = WhatsAppDripEnrollmentStatuses.Active;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return null;
            return ReadSequence(reader);
        }

        private async Task<DripEnrollmentRow?> LoadEnrollment(IDb db, long id)
        {
            using var command = db.GetCommand(@"
                SELECT * FROM whatsapp_drip_enrollments WHERE id = @id LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return null;
            return ReadEnrollment(reader);
        }

        private async Task<Dictionary<string, string>> LoadEnquiryContext(IDb db, long? enquiryId)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (enquiryId is not > 0) return dict;
            using var command = db.GetCommand(@"
                SELECT name, owner_name, business_name, mobile, status, tags, city, area, category, website
                FROM enquiries WHERE id = @id LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = enquiryId.Value;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return dict;
            return WhatsAppCampaignVariableResolver.LeadFieldBag(
                reader["name"]?.ToString(),
                reader["owner_name"]?.ToString(),
                reader["business_name"]?.ToString(),
                reader["city"]?.ToString(),
                reader["area"]?.ToString(),
                reader["category"]?.ToString(),
                reader["website"]?.ToString(),
                reader["mobile"]?.ToString());
        }

        private async Task<string> GetOrganisationName(IDb db, long organisationId)
        {
            using var command = db.GetCommand("SELECT name FROM organisations WHERE id = @id LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = organisationId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return "";
            return reader["name"]?.ToString() ?? "";
        }

        private async Task EnsureConnectionOwned(IDb db, long orgId, long connectionId)
        {
            using var command = db.GetCommand(@"
                SELECT 1
                FROM whatsapp_connections wc
                INNER JOIN organization_integrations oi ON oi.id = wc.integration_id
                WHERE wc.id = @id AND oi.organisation_id = @organisation_id
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = connectionId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) throw new Exception("WhatsApp connection not found for this organisation.");
        }

        private async Task<WhatsAppTemplateDto> LoadApprovedTemplate(
            IDb db, long organisationId, long connectionId, long templateId)
        {
            using var command = db.GetCommand(@"
                SELECT id, template_name, language_code, category, components_json, content, variable_mappings_json, status
                FROM message_templates
                WHERE id = @id AND organisation_id = @organisation_id
                  AND whatsapp_connection_id = @whatsapp_connection_id
                  AND channel = 'whatsapp' AND is_archived = FALSE
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = templateId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = connectionId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) throw new Exception("Template not found.");
            var status = reader["status"]?.ToString() ?? "";
            if (!string.Equals(status, WhatsAppTemplateStatuses.Approved, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception($"Template is not approved (status: {status}).");
            }
            return new WhatsAppTemplateDto
            {
                id = templateId,
                template_name = reader["template_name"]?.ToString() ?? "",
                language_code = reader["language_code"]?.ToString() ?? "",
                category = reader["category"]?.ToString() ?? "",
                components_json = reader["components_json"]?.ToString() ?? "[]",
                content = reader["content"]?.ToString() ?? "",
                variable_mappings_json = reader["variable_mappings_json"]?.ToString() ?? "[]",
                status = status,
            };
        }

        private async Task<WhatsAppOrgConnectionContext?> LoadConnection(IDb db, long connectionId, long orgId)
        {
            using var command = db.GetCommand(@"
                SELECT
                    oi.organisation_id, oi.id AS integration_id, oi.status, oi.is_active,
                    wc.id AS whatsapp_connection_id, wc.phone_number_id, wc.waba_id, wc.business_phone,
                    s.encrypted_value
                FROM whatsapp_connections wc
                INNER JOIN organization_integrations oi ON oi.id = wc.integration_id
                LEFT JOIN integration_secrets s
                    ON s.integration_id = oi.id AND s.secret_type = @secret_type
                WHERE wc.id = @whatsapp_connection_id
                  AND oi.organisation_id = @organisation_id
                  AND oi.provider = 'whatsapp'
                LIMIT 1;");
            db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = connectionId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "secret_type", DbTypes.Types.String).Value = IntegrationSecretTypes.AccessToken;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return null;

            var encrypted = reader["encrypted_value"] == DBNull.Value ? "" : reader["encrypted_value"].ToString() ?? "";
            var token = "";
            if (!string.IsNullOrEmpty(encrypted))
            {
                try { token = _secretProtector.Decrypt(encrypted); }
                catch (Exception ex) { _logger.LogError(ex, "Failed to decrypt WhatsApp token for drip dispatch"); }
            }

            return new WhatsAppOrgConnectionContext
            {
                organisation_id = Convert.ToInt64(reader["organisation_id"]),
                integration_id = Convert.ToInt64(reader["integration_id"]),
                whatsapp_connection_id = Convert.ToInt64(reader["whatsapp_connection_id"]),
                phone_number_id = reader["phone_number_id"]?.ToString() ?? "",
                waba_id = reader["waba_id"]?.ToString() ?? "",
                business_phone = reader["business_phone"]?.ToString() ?? "",
                status = reader["status"]?.ToString() ?? "",
                is_active = reader["is_active"] != DBNull.Value && Convert.ToBoolean(reader["is_active"]),
                access_token = token,
            };
        }

        private async Task<string> GetConsentStatus(IDb db, long organisationId, string phone, string purpose)
        {
            purpose = NormalizeCategory(purpose);
            using var command = db.GetCommand(@"
                SELECT status FROM whatsapp_communication_consent
                WHERE organisation_id = @organisation_id
                  AND phone_normalized = @phone_normalized
                  AND purpose = @purpose
                LIMIT 1;");
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "phone_normalized", DbTypes.Types.String).Value = phone;
            db.AddParameter(command, "purpose", DbTypes.Types.String).Value = purpose;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return WhatsAppConsentStatuses.Unknown;
            return reader["status"]?.ToString() ?? WhatsAppConsentStatuses.Unknown;
        }

        private static WhatsAppDripSequenceDto ReadSequence(DbDataReader reader) => new()
        {
            id = Convert.ToInt64(reader["id"]),
            organisation_id = Convert.ToInt64(reader["organisation_id"]),
            whatsapp_connection_id = Convert.ToInt64(reader["whatsapp_connection_id"]),
            name = reader["name"]?.ToString() ?? "",
            status = reader["status"]?.ToString() ?? WhatsAppDripSequenceStatuses.Draft,
            category = reader["category"]?.ToString() ?? WhatsAppConsentPurposes.Marketing,
            daily_send_limit = reader["daily_send_limit"] == DBNull.Value ? 40 : Convert.ToInt32(reader["daily_send_limit"]),
            created_at = reader["created_at"] == DBNull.Value ? DateTime.UtcNow : Convert.ToDateTime(reader["created_at"]),
            updated_at = reader["updated_at"] == DBNull.Value ? DateTime.UtcNow : Convert.ToDateTime(reader["updated_at"]),
            business_phone = reader["business_phone"]?.ToString() ?? "",
            active_enrollment_count = reader["active_enrollment_count"] == DBNull.Value
                ? 0
                : Convert.ToInt32(reader["active_enrollment_count"]),
        };

        private static DripEnrollmentRow ReadEnrollment(DbDataReader reader) => new()
        {
            id = Convert.ToInt64(reader["id"]),
            sequence_id = Convert.ToInt64(reader["sequence_id"]),
            organisation_id = Convert.ToInt64(reader["organisation_id"]),
            lead_id = reader["lead_id"] == DBNull.Value ? null : Convert.ToInt64(reader["lead_id"]),
            enquiry_id = reader["enquiry_id"] == DBNull.Value ? null : Convert.ToInt64(reader["enquiry_id"]),
            display_name = reader["display_name"]?.ToString() ?? "",
            phone_normalized = reader["phone_normalized"]?.ToString() ?? "",
            current_step = Convert.ToInt32(reader["current_step"]),
            status = reader["status"]?.ToString() ?? WhatsAppDripEnrollmentStatuses.Active,
        };

        private static void ValidateUpsert(WhatsAppDripSequenceUpsertReq req)
        {
            if (string.IsNullOrWhiteSpace(req.name)) throw new Exception("Name is required.");
            if (req.whatsapp_connection_id <= 0) throw new Exception("WhatsApp connection is required.");
            if (req.steps == null || req.steps.Count == 0) throw new Exception("At least one step is required.");
        }

        private static string NormalizeSequenceStatus(string? status)
        {
            status = (status ?? "").Trim().ToLowerInvariant();
            return status switch
            {
                WhatsAppDripSequenceStatuses.Active => WhatsAppDripSequenceStatuses.Active,
                WhatsAppDripSequenceStatuses.Paused => WhatsAppDripSequenceStatuses.Paused,
                WhatsAppDripSequenceStatuses.Archived => WhatsAppDripSequenceStatuses.Archived,
                _ => WhatsAppDripSequenceStatuses.Draft,
            };
        }

        private static string NormalizeCategory(string? category) =>
            (category ?? "").Trim().ToLowerInvariant() switch
            {
                "utility" => WhatsAppConsentPurposes.Utility,
                "transactional" => WhatsAppConsentPurposes.Transactional,
                _ => WhatsAppConsentPurposes.Marketing,
            };

        private static bool IsMarketing(string purpose) =>
            !string.Equals(purpose, WhatsAppConsentPurposes.Utility, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(purpose, WhatsAppConsentPurposes.Transactional, StringComparison.OrdinalIgnoreCase);

        private long RequireOrg()
        {
            var resolver = new OrganisationScopeResolver(new TenantAccessService(_dbProvider, _requestState), _requestState);
            var orgId = resolver.ResolveAsync(0, requireClientsPermission: true).GetAwaiter().GetResult();
            if (orgId <= 0) throw new Exception("Organisation is required.");
            return orgId;
        }

        private static string NormalizePhone(string? value) =>
            WhatsAppInboundContactRules.NormalizePhoneDigits(value);

        private static void Bump(Dictionary<string, int> dict, string key)
        {
            dict.TryGetValue(key, out var n);
            dict[key] = n + 1;
        }

        private static string Truncate(string? value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..max];

        private static List<WhatsAppCampaignVariableMap> DeserializeMappings(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<List<WhatsAppCampaignVariableMap>>(
                    string.IsNullOrWhiteSpace(json) ? "[]" : json) ?? new List<WhatsAppCampaignVariableMap>();
            }
            catch { return new List<WhatsAppCampaignVariableMap>(); }
        }

        private static Dictionary<string, string> ResolveVariables(
            List<WhatsAppCampaignVariableMap> mappings,
            string customerName,
            string phone,
            string organisationName,
            Dictionary<string, string> enquiryContext)
        {
            return WhatsAppCampaignVariableResolver.Resolve(
                mappings, enquiryContext, customerName, phone, organisationName);
        }

        private static (List<string> header, List<string> body, List<string> unresolved) BuildTemplateParameters(
            string componentsJson,
            Dictionary<string, string> vars,
            List<WhatsAppCampaignVariableMap> mappings)
        {
            var headerText = "";
            var bodyText = "";
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(componentsJson) ? "[]" : componentsJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in doc.RootElement.EnumerateArray())
                    {
                        var type = c.TryGetProperty("type", out var t) ? t.GetString()?.ToUpperInvariant() : "";
                        var text = c.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : "";
                        if (type == "HEADER") headerText = text;
                        if (type == "BODY") bodyText = text;
                    }
                }
            }
            catch { /* ignore */ }

            List<string> OrderedParams(string text)
            {
                var list = new List<string>();
                foreach (Match m in PlaceholderRegex.Matches(text ?? ""))
                {
                    var key = "{{" + m.Groups[1].Value + "}}";
                    vars.TryGetValue(key, out var value);
                    list.Add(value ?? "");
                }
                return list;
            }

            var unresolved = new List<string>();
            foreach (Match m in PlaceholderRegex.Matches(bodyText + " " + headerText))
            {
                var key = "{{" + m.Groups[1].Value + "}}";
                var map = mappings.FirstOrDefault(x =>
                    string.Equals(NormalizePlaceholder(x.placeholder), key, StringComparison.OrdinalIgnoreCase));
                vars.TryGetValue(key, out var value);
                if (string.IsNullOrWhiteSpace(value) && (map == null || !map.allow_empty))
                {
                    if (!unresolved.Contains(key)) unresolved.Add(key);
                }
            }

            return (OrderedParams(headerText), OrderedParams(bodyText), unresolved);
        }

        private static string NormalizePlaceholder(string? ph)
        {
            ph = (ph ?? "").Trim();
            if (PlaceholderRegex.IsMatch(ph)) return ph;
            if (int.TryParse(ph, out var n)) return "{{" + n + "}}";
            return ph;
        }

        private sealed class EnrollCandidate
        {
            public string source_type { get; set; } = "";
            public long? lead_id { get; set; }
            public long? enquiry_id { get; set; }
            public string display_name { get; set; } = "";
            public string phone { get; set; } = "";
        }

        private sealed class DripEnrollmentRow
        {
            public long id { get; set; }
            public long sequence_id { get; set; }
            public long organisation_id { get; set; }
            public long? lead_id { get; set; }
            public long? enquiry_id { get; set; }
            public string display_name { get; set; } = "";
            public string phone_normalized { get; set; } = "";
            public int current_step { get; set; }
            public string status { get; set; } = "";
        }
    }
}