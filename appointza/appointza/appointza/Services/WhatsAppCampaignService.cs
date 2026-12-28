using System.Data.Common;
using System.Text.Json;
using System.Text.RegularExpressions;
using appointza.Models;
using appointza.Utils;

namespace appointza.Services
{
    public class WhatsAppCampaignService
    {
        private static readonly Regex PlaceholderRegex = new(@"\{\{(\d+)\}\}", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedFieldKeys = WhatsAppCampaignVariableResolver.AllowedFieldKeys;

        private readonly IDbProvider _dbProvider;
        private readonly RequestState _requestState;
        private readonly ILogger<WhatsAppCampaignService> _logger;
        private readonly OrganisationScopeResolver _orgScope;

        public WhatsAppCampaignService(
            IDbProvider dbProvider,
            RequestState requestState,
            ILogger<WhatsAppCampaignService> logger)
        {
            _dbProvider = dbProvider;
            _requestState = requestState;
            _logger = logger;
            _orgScope = new OrganisationScopeResolver(new TenantAccessService(dbProvider, requestState), requestState);
        }

        public async Task<List<WhatsAppCampaignDto>> Select(WhatsAppCampaignSelectReq req)
        {
            var orgId = RequireOrg();
            var limit = req.limit <= 0 ? 50 : Math.Min(req.limit, 200);
            var offset = Math.Max(0, req.offset);
            var search = (req.search ?? "").Trim();
            var status = (req.status ?? "").Trim();

            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var sql = @"
                SELECT c.*, t.template_name, t.status AS template_status, wc.business_phone, wc.waba_id
                FROM whatsapp_campaigns c
                LEFT JOIN message_templates t ON t.id = c.message_template_id
                LEFT JOIN whatsapp_connections wc ON wc.id = c.whatsapp_connection_id
                WHERE c.organisation_id = @organisation_id
            ";
            if (!string.IsNullOrEmpty(status)) sql += " AND c.status = @status";
            if (!string.IsNullOrEmpty(search)) sql += " AND c.name ILIKE @search";
            sql += " ORDER BY c.created_at DESC, c.id DESC LIMIT @limit OFFSET @offset;";

            using var command = db.GetCommand(sql);
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
            db.AddParameter(command, "offset", DbTypes.Types.Integer).Value = offset;
            if (!string.IsNullOrEmpty(status))
                db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
            if (!string.IsNullOrEmpty(search))
                db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

            var list = new List<WhatsAppCampaignDto>();
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync()) list.Add(ReadCampaign(reader));
            return list;
        }

        public async Task<WhatsAppCampaignDto?> GetById(long id)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            return await GetCampaign(db, orgId, id);
        }

        public async Task<WhatsAppCampaignDto> Create(WhatsAppCampaignUpsertReq req)
        {
            var orgId = RequireOrg();
            ValidateUpsertBasics(req);

            using var db = await _dbProvider.GetDb();
            await db.Connect();
            await EnsureConnectionOwned(db, orgId, req.whatsapp_connection_id);
            if (req.message_template_id is > 0)
            {
                await EnsureApprovedTemplate(db, orgId, req.whatsapp_connection_id, req.message_template_id.Value);
            }

            var audienceJson = JsonSerializer.Serialize(req.audience ?? new WhatsAppCampaignAudienceConfig());
            var mappingJson = JsonSerializer.Serialize(req.variable_mapping ?? new List<WhatsAppCampaignVariableMap>());
            var now = DateTime.UtcNow;
            var userId = SafeUserId();

            using var command = db.GetCommand(@"
                INSERT INTO whatsapp_campaigns (
                    organisation_id, whatsapp_connection_id, message_template_id, name, description, category,
                    audience_configuration, variable_mapping, status, timezone, version, created_by, created_at, updated_at
                ) VALUES (
                    @organisation_id, @whatsapp_connection_id, @message_template_id, @name, @description, @category,
                    @audience_configuration, @variable_mapping, @status, 'UTC', 1, @created_by, @created_at, @updated_at
                ) RETURNING id;");
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = req.whatsapp_connection_id;
            db.AddParameter(command, "message_template_id", DbTypes.Types.Long).Value =
                req.message_template_id is > 0 ? req.message_template_id.Value : DBNull.Value;
            db.AddParameter(command, "name", DbTypes.Types.String).Value = req.name.Trim();
            db.AddParameter(command, "description", DbTypes.Types.String).Value = req.description?.Trim() ?? "";
            db.AddParameter(command, "category", DbTypes.Types.String).Value =
                (req.category ?? WhatsAppConsentPurposes.Marketing).Trim().ToLowerInvariant();
            db.AddParameter(command, "audience_configuration", DbTypes.Types.String).Value = audienceJson;
            db.AddParameter(command, "variable_mapping", DbTypes.Types.String).Value = mappingJson;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppCampaignStatuses.Draft;
            db.AddParameter(command, "created_by", DbTypes.Types.Long).Value = userId > 0 ? userId : DBNull.Value;
            db.AddParameter(command, "created_at", DbTypes.Types.DateTime).Value = now;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = now;

            long id;
            using (var reader = await db.Execute(command))
            {
                if (!await reader.ReadAsync()) throw new Exception("Failed to create campaign.");
                id = Convert.ToInt64(reader["id"]);
            }
            return (await GetCampaign(db, orgId, id))!;
        }

        public async Task<WhatsAppCampaignDto> Update(long id, WhatsAppCampaignUpsertReq req)
        {
            var orgId = RequireOrg();
            ValidateUpsertBasics(req);

            using var db = await _dbProvider.GetDb();
            await db.Connect();
            var existing = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (!WhatsAppCampaignStateMachine.IsEditable(existing.status))
            {
                throw new Exception($"Campaign in status '{existing.status}' cannot be edited.");
            }

            await EnsureConnectionOwned(db, orgId, req.whatsapp_connection_id);
            if (req.message_template_id is > 0)
            {
                await EnsureApprovedTemplate(db, orgId, req.whatsapp_connection_id, req.message_template_id.Value);
            }

            var audienceJson = JsonSerializer.Serialize(req.audience ?? new WhatsAppCampaignAudienceConfig());
            var mappingJson = JsonSerializer.Serialize(req.variable_mapping ?? new List<WhatsAppCampaignVariableMap>());
            var expected = req.expected_version ?? existing.version;

            using var command = db.GetCommand(@"
                UPDATE whatsapp_campaigns
                SET whatsapp_connection_id = @whatsapp_connection_id,
                    message_template_id = @message_template_id,
                    name = @name,
                    description = @description,
                    category = @category,
                    audience_configuration = @audience_configuration,
                    variable_mapping = @variable_mapping,
                    status = @status,
                    validated_at = NULL,
                    validation_summary = '',
                    version = version + 1,
                    updated_at = @updated_at
                WHERE id = @id AND organisation_id = @organisation_id AND version = @expected_version;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "expected_version", DbTypes.Types.Integer).Value = expected;
            db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = req.whatsapp_connection_id;
            db.AddParameter(command, "message_template_id", DbTypes.Types.Long).Value =
                req.message_template_id is > 0 ? req.message_template_id.Value : DBNull.Value;
            db.AddParameter(command, "name", DbTypes.Types.String).Value = req.name.Trim();
            db.AddParameter(command, "description", DbTypes.Types.String).Value = req.description?.Trim() ?? "";
            db.AddParameter(command, "category", DbTypes.Types.String).Value =
                (req.category ?? WhatsAppConsentPurposes.Marketing).Trim().ToLowerInvariant();
            db.AddParameter(command, "audience_configuration", DbTypes.Types.String).Value = audienceJson;
            db.AddParameter(command, "variable_mapping", DbTypes.Types.String).Value = mappingJson;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppCampaignStatuses.Draft;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;

            await db.ExecuteNonQuery(command);
            var updated = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (updated.version == existing.version)
            {
                throw new Exception("Campaign was modified by another user. Refresh and try again.");
            }
            return updated;
        }

        public async Task<WhatsAppCampaignAudiencePreviewResult> PreviewAudience(WhatsAppCampaignAudiencePreviewReq req)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();
            if (req.whatsapp_connection_id > 0)
            {
                await EnsureConnectionOwned(db, orgId, req.whatsapp_connection_id);
            }
            return await BuildAudiencePreview(db, orgId, req.audience ?? new WhatsAppCampaignAudienceConfig(),
                req.category ?? WhatsAppConsentPurposes.Marketing, Math.Clamp(req.sample_limit, 1, 50));
        }

        public async Task<WhatsAppCampaignValidateResult> Validate(long id)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var campaign = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (!WhatsAppCampaignStateMachine.CanTransition(campaign.status, WhatsAppCampaignStatuses.Validating) &&
                campaign.status != WhatsAppCampaignStatuses.Validating &&
                campaign.status != WhatsAppCampaignStatuses.Draft &&
                campaign.status != WhatsAppCampaignStatuses.Ready &&
                campaign.status != WhatsAppCampaignStatuses.Failed)
            {
                throw new Exception($"Cannot validate campaign in status '{campaign.status}'.");
            }

            await SetStatus(db, orgId, id, campaign.version, WhatsAppCampaignStatuses.Validating);

            try
            {
                var errors = new List<string>();
                if (string.IsNullOrWhiteSpace(campaign.name)) errors.Add("Campaign name is required.");
                if (campaign.whatsapp_connection_id <= 0) errors.Add("WhatsApp connection is required.");
                if (campaign.message_template_id is not > 0) errors.Add("An approved template is required.");

                try
                {
                    await EnsureConnectionOwned(db, orgId, campaign.whatsapp_connection_id);
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }

                WhatsAppTemplateDto? template = null;
                if (campaign.message_template_id is > 0)
                {
                    try
                    {
                        template = await EnsureApprovedTemplate(
                            db, orgId, campaign.whatsapp_connection_id, campaign.message_template_id.Value);
                    }
                    catch (Exception ex)
                    {
                        errors.Add(ex.Message);
                    }
                }

                var audienceConfig = DeserializeAudience(campaign.audience_configuration);
                var mappings = CorrectCampaignMappings(
                    DeserializeMappings(campaign.variable_mapping), template);
                errors.AddRange(ValidateMappings(mappings, template));

                var candidates = await CollectCandidates(db, orgId, audienceConfig);
                var consentMap = await LoadConsentMapAsync(db, orgId, campaign.category);
                var evaluated = EvaluateAudience(
                    candidates, consentMap, audienceConfig, campaign.category, 20);
                var audience = evaluated.Preview;

                if (audience.eligible_count <= 0)
                {
                    errors.Add("No eligible recipients after consent and phone validation.");
                }

                // Persist recipient snapshot in bulk batches for audit / Phase 6.
                await ReplaceRecipientsBulk(db, orgId, id, evaluated.Recipients, evaluated.PhonesToAttest);

                var isValid = errors.Count == 0;
                var summary = isValid
                    ? $"Ready: {audience.eligible_count} eligible, {audience.excluded_count} excluded of {audience.selected_count} selected."
                    : string.Join(" ", errors);

                var nextStatus = isValid ? WhatsAppCampaignStatuses.Ready : WhatsAppCampaignStatuses.Draft;
                using (var command = db.GetCommand(@"
                    UPDATE whatsapp_campaigns
                    SET status = @status,
                        selected_count = @selected_count,
                        eligible_count = @eligible_count,
                        excluded_count = @excluded_count,
                        variable_mapping = @variable_mapping,
                        validation_summary = @validation_summary,
                        validated_at = @validated_at,
                        version = version + 1,
                        updated_at = @updated_at
                    WHERE id = @id AND organisation_id = @organisation_id;"))
                {
                    db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
                    db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
                    db.AddParameter(command, "status", DbTypes.Types.String).Value = nextStatus;
                    db.AddParameter(command, "selected_count", DbTypes.Types.Integer).Value = audience.selected_count;
                    db.AddParameter(command, "eligible_count", DbTypes.Types.Integer).Value = audience.eligible_count;
                    db.AddParameter(command, "excluded_count", DbTypes.Types.Integer).Value = audience.excluded_count;
                    db.AddParameter(command, "variable_mapping", DbTypes.Types.String).Value =
                        JsonSerializer.Serialize(mappings);
                    db.AddParameter(command, "validation_summary", DbTypes.Types.String).Value = summary;
                    db.AddParameter(command, "validated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
                    await db.ExecuteNonQuery(command);
                }

                return new WhatsAppCampaignValidateResult
                {
                    is_valid = isValid,
                    errors = errors,
                    campaign = await GetCampaign(db, orgId, id),
                    audience = audience,
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "WhatsApp campaign {CampaignId} validation failed (org {OrgId})", id, orgId);
                try
                {
                    await SetStatus(db, orgId, id, campaign.version, WhatsAppCampaignStatuses.Draft);
                }
                catch (Exception resetEx)
                {
                    _logger.LogWarning(resetEx, "Could not reset WhatsApp campaign {CampaignId} to draft", id);
                }
                throw;
            }
        }

        public async Task<WhatsAppCampaignPreviewResult> PreviewMessages(long id, WhatsAppCampaignPreviewReq req)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var campaign = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (campaign.message_template_id is not > 0)
            {
                throw new Exception("Select an approved template before previewing.");
            }

            var template = await EnsureApprovedTemplate(
                db, orgId, campaign.whatsapp_connection_id, campaign.message_template_id.Value);
            var mappings = CorrectCampaignMappings(
                DeserializeMappings(campaign.variable_mapping), template);
            var orgName = await GetOrganisationName(db, orgId);

            var sampleLimit = Math.Clamp(req.sample_count <= 0 ? 3 : req.sample_count, 1, 10);
            var recipients = await LoadRecipientSamples(db, orgId, id, sampleLimit);
            if (recipients.Count == 0)
            {
                // Build ephemeral samples without claiming dispatch.
                var preview = await BuildAudiencePreview(
                    db, orgId, DeserializeAudience(campaign.audience_configuration), campaign.category, sampleLimit);
                recipients = preview.samples
                    .Where(s => s.eligibility_status == "eligible")
                    .Take(sampleLimit)
                    .ToList();
            }

            var samples = new List<WhatsAppCampaignMessagePreview>();
            foreach (var r in recipients)
            {
                var leadFields = await LoadLeadFieldsForRecipient(db, orgId, r);
                var resolved = WhatsAppCampaignVariableResolver.Resolve(
                    mappings, leadFields, r.display_name, r.phone_normalized, orgName);
                var unresolved = mappings
                    .Where(m => !m.allow_empty &&
                                string.IsNullOrWhiteSpace(resolved.GetValueOrDefault(
                                    WhatsAppCampaignVariableResolver.NormalizePlaceholder(m.placeholder))))
                    .Select(m => m.placeholder)
                    .ToList();

                var parts = ExtractTemplateParts(template.components_json);
                samples.Add(new WhatsAppCampaignMessagePreview
                {
                    display_name = r.display_name,
                    phone_normalized = MaskPhone(r.phone_normalized),
                    header = ApplyPlaceholders(parts.header, resolved),
                    body = ApplyPlaceholders(parts.body, resolved),
                    footer = parts.footer,
                    resolved_variables = resolved,
                    unresolved_required = unresolved,
                });
            }

            return new WhatsAppCampaignPreviewResult
            {
                campaign = campaign,
                template = SanitizeTemplate(template),
                samples = samples,
            };
        }

        public async Task<WhatsAppCampaignDto> Schedule(long id, WhatsAppCampaignScheduleReq req)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var campaign = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (!WhatsAppCampaignStateMachine.IsSchedulable(campaign.status))
            {
                throw new Exception("Campaign must be validated and Ready before scheduling.");
            }
            if (req.scheduled_at_utc <= DateTime.UtcNow.AddMinutes(1))
            {
                throw new Exception("Scheduled time must be in the future (UTC).");
            }
            if (campaign.eligible_count <= 0)
            {
                throw new Exception("Campaign has no eligible recipients.");
            }
            if (campaign.message_template_id is > 0)
            {
                await EnsureApprovedTemplate(db, orgId, campaign.whatsapp_connection_id, campaign.message_template_id.Value);
            }

            var expected = req.expected_version ?? campaign.version;
            using var command = db.GetCommand(@"
                UPDATE whatsapp_campaigns
                SET status = @status,
                    scheduled_at = @scheduled_at,
                    timezone = @timezone,
                    version = version + 1,
                    updated_at = @updated_at
                WHERE id = @id AND organisation_id = @organisation_id AND version = @expected_version
                  AND status = @ready;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "expected_version", DbTypes.Types.Integer).Value = expected;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppCampaignStatuses.Scheduled;
            db.AddParameter(command, "ready", DbTypes.Types.String).Value = WhatsAppCampaignStatuses.Ready;
            db.AddParameter(command, "scheduled_at", DbTypes.Types.DateTime).Value = DateTime.SpecifyKind(req.scheduled_at_utc, DateTimeKind.Utc);
            db.AddParameter(command, "timezone", DbTypes.Types.String).Value =
                string.IsNullOrWhiteSpace(req.timezone) ? "UTC" : req.timezone.Trim();
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);

            var updated = await GetCampaign(db, orgId, id);
            if (updated == null || updated.status != WhatsAppCampaignStatuses.Scheduled)
            {
                throw new Exception("Could not schedule campaign (concurrency or invalid state). Refresh and try again.");
            }

            // Phase 5 stores schedule only — no dispatch, no fake sent status.
            _logger.LogInformation("WhatsApp campaign {CampaignId} scheduled for {At} (org {OrgId})", id, req.scheduled_at_utc, orgId);
            return updated;
        }

        public async Task<WhatsAppCampaignDto> Cancel(long id, int? expectedVersion = null)
        {
            var orgId = RequireOrg();
            using var db = await _dbProvider.GetDb();
            await db.Connect();

            var campaign = await GetCampaign(db, orgId, id) ?? throw new Exception("Campaign not found.");
            if (!WhatsAppCampaignStateMachine.CanTransition(campaign.status, WhatsAppCampaignStatuses.Cancelled))
            {
                throw new Exception($"Cannot cancel campaign in status '{campaign.status}'.");
            }

            var expected = expectedVersion ?? campaign.version;
            using var command = db.GetCommand(@"
                UPDATE whatsapp_campaigns
                SET status = @status,
                    scheduled_at = NULL,
                    version = version + 1,
                    updated_at = @updated_at
                WHERE id = @id AND organisation_id = @organisation_id AND version = @expected_version;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "expected_version", DbTypes.Types.Integer).Value = expected;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppCampaignStatuses.Cancelled;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);

            return (await GetCampaign(db, orgId, id))!;
        }

        public async Task<WhatsAppCampaignAudiencePreviewResult> BuildAudiencePreview(
            IDb db,
            long organisationId,
            WhatsAppCampaignAudienceConfig config,
            string purpose,
            int sampleLimit)
        {
            var candidates = await CollectCandidates(db, organisationId, config);
            var consentMap = await LoadConsentMapAsync(db, organisationId, purpose);
            return EvaluateAudience(candidates, consentMap, config, purpose, sampleLimit).Preview;
        }

        private async Task<Dictionary<string, string>> LoadConsentMapAsync(
            IDb db,
            long organisationId,
            string purpose)
        {
            purpose = NormalizePurpose(purpose);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            using var command = db.GetCommand(@"
                SELECT phone_normalized, status
                FROM whatsapp_communication_consent
                WHERE organisation_id = @organisation_id
                  AND purpose = @purpose;");
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "purpose", DbTypes.Types.String).Value = purpose;
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                var phone = reader["phone_normalized"]?.ToString() ?? "";
                if (string.IsNullOrEmpty(phone)) continue;
                map[phone] = reader["status"]?.ToString() ?? WhatsAppConsentStatuses.Unknown;
            }
            return map;
        }

        private static AudienceEvaluationResult EvaluateAudience(
            List<AudienceCandidate> candidates,
            IReadOnlyDictionary<string, string> consentMap,
            WhatsAppCampaignAudienceConfig config,
            string purpose,
            int sampleLimit)
        {
            var result = new WhatsAppCampaignAudiencePreviewResult();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var samples = new List<WhatsAppCampaignRecipientSample>();
            var recipients = new List<PreparedRecipient>();
            var phonesToAttest = new List<string>();
            var attestedSet = new HashSet<string>(StringComparer.Ordinal);
            var marketing = IsMarketingPurpose(purpose);

            foreach (var c in candidates)
            {
                var phone = NormalizePhone(c.phone);
                if (!string.IsNullOrEmpty(phone) && phone.Length >= 10 && !seen.Add(phone))
                {
                    result.selected_count++;
                    result.excluded_count++;
                    Bump(result.exclusion_reasons, "duplicate");
                    MaybeSample(samples, sampleLimit, c, phone, "excluded", "duplicate");
                    continue;
                }

                result.selected_count++;

                if (string.IsNullOrEmpty(phone) || phone.Length < 10)
                {
                    result.excluded_count++;
                    Bump(result.exclusion_reasons, "invalid_phone");
                    MaybeSample(samples, sampleLimit, c, phone, "excluded", "invalid_phone");
                    if (!string.IsNullOrEmpty(phone))
                    {
                        recipients.Add(new PreparedRecipient(c, phone, "excluded", "invalid_phone",
                            WhatsAppCampaignRecipientProcessingStatuses.Skipped));
                    }
                    continue;
                }

                var consent = consentMap.TryGetValue(phone, out var storedConsent)
                    ? storedConsent
                    : WhatsAppConsentStatuses.Unknown;

                if (consent == WhatsAppConsentStatuses.OptedOut)
                {
                    result.excluded_count++;
                    Bump(result.exclusion_reasons, "opted_out");
                    MaybeSample(samples, sampleLimit, c, phone, "excluded", "opted_out");
                    recipients.Add(new PreparedRecipient(c, phone, "excluded", "opted_out",
                        WhatsAppCampaignRecipientProcessingStatuses.Skipped));
                    continue;
                }

                // Marketing requires opted_in unless the org user attested permission in CRM UI.
                // Opted-out is always blocked. Utility/transactional allow unknown with valid phone.
                if (marketing
                    && consent != WhatsAppConsentStatuses.OptedIn
                    && !config.attested_marketing_consent)
                {
                    result.excluded_count++;
                    Bump(result.exclusion_reasons, "missing_consent");
                    MaybeSample(samples, sampleLimit, c, phone, "excluded", "missing_consent");
                    recipients.Add(new PreparedRecipient(c, phone, "excluded", "missing_consent",
                        WhatsAppCampaignRecipientProcessingStatuses.Skipped));
                    continue;
                }

                if (config.attested_marketing_consent
                    && marketing
                    && consent != WhatsAppConsentStatuses.OptedIn
                    && attestedSet.Add(phone))
                {
                    phonesToAttest.Add(phone);
                }

                result.eligible_count++;
                MaybeSample(samples, sampleLimit, c, phone, "eligible", "");
                recipients.Add(new PreparedRecipient(c, phone, "eligible", "",
                    WhatsAppCampaignRecipientProcessingStatuses.Pending));
            }

            result.samples = samples;
            return new AudienceEvaluationResult(result, recipients, phonesToAttest);
        }

        private async Task ReplaceRecipientsBulk(
            IDb db,
            long organisationId,
            long campaignId,
            List<PreparedRecipient> recipients,
            List<string> phonesToAttest)
        {
            using (var del = db.GetCommand(@"
                DELETE FROM whatsapp_campaign_recipients
                WHERE campaign_id = @campaign_id AND organisation_id = @organisation_id;"))
            {
                db.AddParameter(del, "campaign_id", DbTypes.Types.Long).Value = campaignId;
                db.AddParameter(del, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                await db.ExecuteNonQuery(del);
            }

            await UpsertMarketingConsentAttestedBatch(db, organisationId, phonesToAttest);

            const int batchSize = 200;
            var now = DateTime.UtcNow;
            for (var start = 0; start < recipients.Count; start += batchSize)
            {
                var count = Math.Min(batchSize, recipients.Count - start);
                var valuesSql = new List<string>(count);
                using var insert = db.GetCommand();
                db.AddParameter(insert, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(insert, "campaign_id", DbTypes.Types.Long).Value = campaignId;
                db.AddParameter(insert, "created_at", DbTypes.Types.DateTime).Value = now;

                for (var i = 0; i < count; i++)
                {
                    var item = recipients[start + i];
                    var c = item.Candidate;
                    valuesSql.Add(
                        $"(@organisation_id, @campaign_id, @st{i}, @si{i}, @ci{i}, @ei{i}, @dn{i}, @ph{i}, @el{i}, @er{i}, @ps{i}, @created_at)");

                    db.AddParameter(insert, $"st{i}", DbTypes.Types.String).Value = c.source_type;
                    db.AddParameter(insert, $"si{i}", DbTypes.Types.Long).Value = c.source_id > 0 ? c.source_id : DBNull.Value;
                    db.AddParameter(insert, $"ci{i}", DbTypes.Types.Long).Value = c.customer_id > 0 ? c.customer_id : DBNull.Value;
                    db.AddParameter(insert, $"ei{i}", DbTypes.Types.Long).Value = c.enquiry_id > 0 ? c.enquiry_id : DBNull.Value;
                    db.AddParameter(insert, $"dn{i}", DbTypes.Types.String).Value = Truncate(c.display_name, 200);
                    db.AddParameter(insert, $"ph{i}", DbTypes.Types.String).Value = item.Phone;
                    db.AddParameter(insert, $"el{i}", DbTypes.Types.String).Value = item.Eligibility;
                    db.AddParameter(insert, $"er{i}", DbTypes.Types.String).Value = item.Reason;
                    db.AddParameter(insert, $"ps{i}", DbTypes.Types.String).Value = item.ProcessingStatus;
                }

                insert.CommandText = @"
                    INSERT INTO whatsapp_campaign_recipients (
                        organisation_id, campaign_id, source_type, source_id, customer_id, enquiry_id,
                        display_name, phone_normalized, eligibility_status, exclusion_reason,
                        processing_status, created_at
                    ) VALUES " + string.Join(", ", valuesSql) + ";";

                await db.ExecuteNonQuery(insert);
            }
        }

        private async Task UpsertMarketingConsentAttestedBatch(IDb db, long organisationId, List<string> phones)
        {
            if (phones.Count == 0) return;

            const int batchSize = 500;
            var now = DateTime.UtcNow;
            for (var start = 0; start < phones.Count; start += batchSize)
            {
                var count = Math.Min(batchSize, phones.Count - start);
                var valuesSql = new List<string>(count);
                using var command = db.GetCommand();
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(command, "purpose", DbTypes.Types.String).Value = WhatsAppConsentPurposes.Marketing;
                db.AddParameter(command, "status", DbTypes.Types.String).Value = WhatsAppConsentStatuses.OptedIn;
                db.AddParameter(command, "source", DbTypes.Types.String).Value = "crm_attested";
                db.AddParameter(command, "notes", DbTypes.Types.String).Value = "Attested by org user in CRM Send WhatsApp";
                db.AddParameter(command, "now", DbTypes.Types.DateTime).Value = now;
                db.AddParameter(command, "opted_out", DbTypes.Types.String).Value = WhatsAppConsentStatuses.OptedOut;

                for (var i = 0; i < count; i++)
                {
                    valuesSql.Add($"(@organisation_id, @ph{i}, @purpose, @status, @source, @now, NULL, @notes, @now, @now)");
                    db.AddParameter(command, $"ph{i}", DbTypes.Types.String).Value = phones[start + i];
                }

                command.CommandText = @"
                    INSERT INTO whatsapp_communication_consent (
                        organisation_id, phone_normalized, purpose, status, source,
                        consented_at, withdrawn_at, notes, created_at, updated_at
                    ) VALUES " + string.Join(", ", valuesSql) + @"
                    ON CONFLICT (organisation_id, phone_normalized, purpose) DO UPDATE SET
                        status = EXCLUDED.status,
                        source = EXCLUDED.source,
                        consented_at = COALESCE(whatsapp_communication_consent.consented_at, EXCLUDED.consented_at),
                        withdrawn_at = NULL,
                        notes = EXCLUDED.notes,
                        updated_at = EXCLUDED.updated_at
                    WHERE whatsapp_communication_consent.status IS DISTINCT FROM @opted_out;";

                await db.ExecuteNonQuery(command);
            }
        }

        private async Task<List<AudienceCandidate>> CollectCandidates(
            IDb db,
            long organisationId,
            WhatsAppCampaignAudienceConfig config)
        {
            var sources = (config.sources ?? new List<string>()).Select(s => s.Trim().ToLowerInvariant()).ToHashSet();
            if (sources.Count == 0)
            {
                sources.Add("client");
                sources.Add("lead");
            }

            var limit = Math.Clamp(config.limit <= 0 ? 5000 : config.limit, 1, 20000);
            var list = new List<AudienceCandidate>();
            var search = (config.search ?? "").Trim();

            var enquiryIds = (config.enquiry_ids ?? new List<long>()).Where(id => id > 0).Distinct().Take(2000).ToList();
            var customerIds = (config.customer_ids ?? new List<long>()).Where(id => id > 0).Distinct().Take(2000).ToList();
            var hasPickedPeople = enquiryIds.Count > 0 || customerIds.Count > 0;

            if ((sources.Contains("client") || sources.Contains("booking")) && enquiryIds.Count == 0)
            {
                var sql = @"
                    SELECT DISTINCT u.id AS customer_id, u.name, u.mobile
                    FROM users u
                    INNER JOIN appoinment a ON a.userid = u.id
                    WHERE a.organisationid = @organisation_id
                      AND a.isactive = TRUE
                      AND COALESCE(u.mobile, '') <> ''
                ";
                if (customerIds.Count > 0)
                    sql += $" AND u.id IN ({string.Join(",", customerIds)})";
                if (config.booking_from.HasValue) sql += " AND a.appoinmentdate >= @booking_from";
                if (config.booking_to.HasValue) sql += " AND a.appoinmentdate <= @booking_to";
                if (!string.IsNullOrEmpty(search) && customerIds.Count == 0)
                    sql += " AND (u.name ILIKE @search OR u.mobile ILIKE @search)";
                sql += " LIMIT @limit;";

                using var command = db.GetCommand(sql);
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
                if (config.booking_from.HasValue)
                    db.AddParameter(command, "booking_from", DbTypes.Types.DateTime).Value = config.booking_from.Value;
                if (config.booking_to.HasValue)
                    db.AddParameter(command, "booking_to", DbTypes.Types.DateTime).Value = config.booking_to.Value;
                if (!string.IsNullOrEmpty(search) && customerIds.Count == 0)
                    db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    list.Add(new AudienceCandidate
                    {
                        source_type = "client",
                        source_id = Convert.ToInt64(reader["customer_id"]),
                        customer_id = Convert.ToInt64(reader["customer_id"]),
                        display_name = reader["name"]?.ToString() ?? "",
                        phone = reader["mobile"]?.ToString() ?? "",
                    });
                }
            }

            if (sources.Contains("lead") || enquiryIds.Count > 0)
            {
                var sql = @"
                    SELECT id,
                           COALESCE(NULLIF(owner_name, ''), NULLIF(name, ''), business_name, '') AS display_name,
                           name, owner_name, business_name, mobile, tags, status, category, city, area, website
                    FROM enquiries
                    WHERE organisation_id = @organisation_id
                      AND is_active = TRUE
                      AND COALESCE(mobile, '') <> ''
                ";
                if (enquiryIds.Count > 0)
                    sql += $" AND id IN ({string.Join(",", enquiryIds)})";
                if (!string.IsNullOrEmpty(config.lead_status) && enquiryIds.Count == 0)
                    sql += " AND LOWER(status) = LOWER(@lead_status)";
                if (!string.IsNullOrEmpty(config.lead_tag) && enquiryIds.Count == 0)
                    sql += " AND tags ILIKE @lead_tag";
                if (!string.IsNullOrEmpty(config.lead_category) && enquiryIds.Count == 0)
                    sql += " AND category ILIKE @lead_category";
                if (!string.IsNullOrEmpty(config.lead_city) && enquiryIds.Count == 0)
                    sql += " AND city ILIKE @lead_city";
                if (!string.IsNullOrEmpty(config.lead_area) && enquiryIds.Count == 0)
                    sql += " AND area ILIKE @lead_area";
                if (!string.IsNullOrEmpty(search) && enquiryIds.Count == 0)
                    sql += " AND (name ILIKE @search OR mobile ILIKE @search OR owner_name ILIKE @search OR business_name ILIKE @search)";
                sql += " LIMIT @limit;";

                using var command = db.GetCommand(sql);
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
                if (!string.IsNullOrEmpty(config.lead_status) && enquiryIds.Count == 0)
                    db.AddParameter(command, "lead_status", DbTypes.Types.String).Value = config.lead_status;
                if (!string.IsNullOrEmpty(config.lead_tag) && enquiryIds.Count == 0)
                    db.AddParameter(command, "lead_tag", DbTypes.Types.String).Value = "%" + config.lead_tag + "%";
                if (!string.IsNullOrEmpty(config.lead_category) && enquiryIds.Count == 0)
                    db.AddParameter(command, "lead_category", DbTypes.Types.String).Value = "%" + config.lead_category + "%";
                if (!string.IsNullOrEmpty(config.lead_city) && enquiryIds.Count == 0)
                    db.AddParameter(command, "lead_city", DbTypes.Types.String).Value = "%" + config.lead_city + "%";
                if (!string.IsNullOrEmpty(config.lead_area) && enquiryIds.Count == 0)
                    db.AddParameter(command, "lead_area", DbTypes.Types.String).Value = "%" + config.lead_area + "%";
                if (!string.IsNullOrEmpty(search) && enquiryIds.Count == 0)
                    db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    list.Add(new AudienceCandidate
                    {
                        source_type = "lead",
                        source_id = Convert.ToInt64(reader["id"]),
                        enquiry_id = Convert.ToInt64(reader["id"]),
                        display_name = reader["display_name"]?.ToString() ?? "",
                        phone = reader["mobile"]?.ToString() ?? "",
                        lead_name = reader["name"]?.ToString() ?? "",
                        owner_name = reader["owner_name"]?.ToString() ?? "",
                        business_name = reader["business_name"]?.ToString() ?? "",
                        city = reader["city"]?.ToString() ?? "",
                        area = reader["area"]?.ToString() ?? "",
                        category = reader["category"]?.ToString() ?? "",
                        website = reader["website"]?.ToString() ?? "",
                    });
                }
            }

            // When picking specific people, skip conversation/event bulk sources.
            if (hasPickedPeople)
            {
                return list;
            }

            if (sources.Contains("conversation"))
            {
                var sql = @"
                    SELECT id, customer_id, customer_wa_id, customer_name
                    FROM whatsapp_conversations
                    WHERE organisation_id = @organisation_id
                      AND COALESCE(customer_wa_id, '') <> ''
                ";
                if (!string.IsNullOrEmpty(search))
                    sql += " AND (customer_name ILIKE @search OR customer_wa_id ILIKE @search)";
                sql += " LIMIT @limit;";

                using var command = db.GetCommand(sql);
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
                if (!string.IsNullOrEmpty(search))
                    db.AddParameter(command, "search", DbTypes.Types.String).Value = "%" + search + "%";

                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    list.Add(new AudienceCandidate
                    {
                        source_type = "conversation",
                        source_id = Convert.ToInt64(reader["id"]),
                        customer_id = reader["customer_id"] == DBNull.Value ? 0 : Convert.ToInt64(reader["customer_id"]),
                        display_name = reader["customer_name"]?.ToString() ?? "",
                        phone = reader["customer_wa_id"]?.ToString() ?? "",
                    });
                }
            }

            if (sources.Contains("event") && config.event_id is > 0)
            {
                var sql = @"
                    SELECT DISTINCT u.id AS customer_id, u.name, u.mobile, eb.id AS booking_id
                    FROM event_bookings eb
                    INNER JOIN events e ON e.id = eb.event_id
                    INNER JOIN users u ON u.id = eb.user_id
                    WHERE e.organisation_id = @organisation_id
                      AND eb.organisation_id = @organisation_id
                      AND eb.event_id = @event_id
                      AND COALESCE(u.mobile, '') <> ''
                    LIMIT @limit;";
                using var command = db.GetCommand(sql);
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                db.AddParameter(command, "event_id", DbTypes.Types.Long).Value = config.event_id.Value;
                db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
                using var reader = await db.Execute(command);
                while (await reader.ReadAsync())
                {
                    list.Add(new AudienceCandidate
                    {
                        source_type = "event",
                        source_id = Convert.ToInt64(reader["booking_id"]),
                        customer_id = Convert.ToInt64(reader["customer_id"]),
                        display_name = reader["name"]?.ToString() ?? "",
                        phone = reader["mobile"]?.ToString() ?? "",
                    });
                }
            }

            return list;
        }

        private async Task EnsureConnectionOwned(IDb db, long organisationId, long connectionId)
        {
            using var command = db.GetCommand(@"
                SELECT 1
                FROM whatsapp_connections wc
                INNER JOIN organization_integrations oi ON oi.id = wc.integration_id
                WHERE wc.id = @id
                  AND oi.organisation_id = @organisation_id
                  AND oi.provider = 'whatsapp'
                  AND oi.is_active = TRUE
                  AND oi.status = @connected
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = connectionId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "connected", DbTypes.Types.String).Value = IntegrationStatuses.Connected;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync())
            {
                throw new Exception("WhatsApp connection not found or not connected for this organisation.");
            }
        }

        private async Task<WhatsAppTemplateDto> EnsureApprovedTemplate(
            IDb db,
            long organisationId,
            long connectionId,
            long templateId)
        {
            using var command = db.GetCommand(@"
                SELECT t.*, wc.business_phone, wc.waba_id
                FROM message_templates t
                LEFT JOIN whatsapp_connections wc ON wc.id = t.whatsapp_connection_id
                WHERE t.id = @id
                  AND t.organisation_id = @organisation_id
                  AND t.whatsapp_connection_id = @whatsapp_connection_id
                  AND t.channel = 'whatsapp'
                  AND t.is_archived = FALSE
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = templateId;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            db.AddParameter(command, "whatsapp_connection_id", DbTypes.Types.Long).Value = connectionId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync())
            {
                throw new Exception("Template not found for this organisation and connection.");
            }

            var status = reader["status"]?.ToString() ?? "";
            if (!string.Equals(status, WhatsAppTemplateStatuses.Approved, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception($"Template is not approved (status: {status}). Only Meta-approved templates can be used.");
            }

            return new WhatsAppTemplateDto
            {
                id = Convert.ToInt64(reader["id"]),
                organisation_id = organisationId,
                whatsapp_connection_id = connectionId,
                template_name = reader["template_name"]?.ToString() ?? "",
                language_code = reader["language_code"]?.ToString() ?? "",
                category = reader["category"]?.ToString() ?? "",
                components_json = reader["components_json"]?.ToString() ?? "[]",
                provider_template_id = reader["provider_template_id"]?.ToString() ?? "",
                status = status,
                provider_status = reader["provider_status"]?.ToString() ?? "",
                content = reader["content"]?.ToString() ?? "",
            };
        }

        private async Task<WhatsAppCampaignDto?> GetCampaign(IDb db, long organisationId, long id)
        {
            using var command = db.GetCommand(@"
                SELECT c.*, t.template_name, t.status AS template_status, wc.business_phone, wc.waba_id
                FROM whatsapp_campaigns c
                LEFT JOIN message_templates t ON t.id = c.message_template_id
                LEFT JOIN whatsapp_connections wc ON wc.id = c.whatsapp_connection_id
                WHERE c.id = @id AND c.organisation_id = @organisation_id
                LIMIT 1;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
            using var reader = await db.Execute(command);
            if (!await reader.ReadAsync()) return null;
            return ReadCampaign(reader);
        }

        private async Task SetStatus(IDb db, long orgId, long id, int expectedVersion, string status)
        {
            using var command = db.GetCommand(@"
                UPDATE whatsapp_campaigns
                SET status = @status, updated_at = @updated_at
                WHERE id = @id AND organisation_id = @organisation_id;");
            db.AddParameter(command, "id", DbTypes.Types.Long).Value = id;
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "status", DbTypes.Types.String).Value = status;
            db.AddParameter(command, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(command);
        }

        private async Task<List<WhatsAppCampaignRecipientSample>> LoadRecipientSamples(
            IDb db, long orgId, long campaignId, int limit)
        {
            var list = new List<WhatsAppCampaignRecipientSample>();
            using var command = db.GetCommand(@"
                SELECT display_name, phone_normalized, source_type, eligibility_status, exclusion_reason, enquiry_id
                FROM whatsapp_campaign_recipients
                WHERE organisation_id = @organisation_id AND campaign_id = @campaign_id
                  AND eligibility_status = 'eligible'
                ORDER BY id ASC
                LIMIT @limit;");
            db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = orgId;
            db.AddParameter(command, "campaign_id", DbTypes.Types.Long).Value = campaignId;
            db.AddParameter(command, "limit", DbTypes.Types.Integer).Value = limit;
            using var reader = await db.Execute(command);
            while (await reader.ReadAsync())
            {
                list.Add(new WhatsAppCampaignRecipientSample
                {
                    display_name = reader["display_name"]?.ToString() ?? "",
                    phone_normalized = reader["phone_normalized"]?.ToString() ?? "",
                    source_type = reader["source_type"]?.ToString() ?? "",
                    eligibility_status = reader["eligibility_status"]?.ToString() ?? "",
                    exclusion_reason = reader["exclusion_reason"]?.ToString() ?? "",
                    enquiry_id = reader["enquiry_id"] == DBNull.Value ? null : Convert.ToInt64(reader["enquiry_id"]),
                });
            }
            return list;
        }

        private async Task<string> GetOrganisationName(IDb db, long organisationId)
        {
            try
            {
                using var command = db.GetCommand("SELECT name FROM organisation WHERE id = @id LIMIT 1;");
                db.AddParameter(command, "id", DbTypes.Types.Long).Value = organisationId;
                using var reader = await db.Execute(command);
                if (await reader.ReadAsync()) return reader["name"]?.ToString() ?? "";
            }
            catch
            {
                // table name may differ; ignore
            }
            return "";
        }

        private static List<WhatsAppCampaignVariableMap> CorrectCampaignMappings(
            List<WhatsAppCampaignVariableMap> mappings,
            WhatsAppTemplateDto? template)
        {
            if (template == null || mappings.Count == 0) return mappings;
            var body = ExtractTemplateParts(template.components_json).body;
            if (string.IsNullOrWhiteSpace(body)) body = template.content ?? "";
            foreach (var map in mappings)
            {
                var index = 0;
                var ph = WhatsAppCampaignVariableResolver.NormalizePlaceholder(map.placeholder);
                if (ph.StartsWith("{{") && ph.EndsWith("}}") &&
                    int.TryParse(ph.Trim('{', '}'), out var n))
                {
                    index = n;
                }
                if (index <= 0) continue;
                map.source_key = WhatsAppTemplateMappingHelper.CorrectMappingKey(index, map.source_key, body);
            }
            return mappings;
        }

        private static List<string> ValidateMappings(List<WhatsAppCampaignVariableMap> mappings, WhatsAppTemplateDto? template)
        {
            if (template == null) return new List<string>();
            var body = ExtractTemplateParts(template.components_json).body;
            return WhatsAppCampaignVariableResolver.ValidateMappingsRequireFallback(mappings, body);
        }

        private async Task<Dictionary<string, string>> LoadLeadFieldsForRecipient(
            IDb db,
            long organisationId,
            WhatsAppCampaignRecipientSample recipient)
        {
            if (recipient.enquiry_id is > 0)
            {
                using var command = db.GetCommand(@"
                    SELECT name, owner_name, business_name, city, area, category, website, mobile
                    FROM enquiries
                    WHERE id = @id AND organisation_id = @organisation_id
                    LIMIT 1;");
                db.AddParameter(command, "id", DbTypes.Types.Long).Value = recipient.enquiry_id.Value;
                db.AddParameter(command, "organisation_id", DbTypes.Types.Long).Value = organisationId;
                using var reader = await db.Execute(command);
                if (await reader.ReadAsync())
                {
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
            }

            return WhatsAppCampaignVariableResolver.LeadFieldBag(
                recipient.display_name, null, null, null, null, null, null, recipient.phone_normalized);
        }

        private static (string header, string body, string footer) ExtractTemplateParts(string componentsJson)
        {
            string header = "", body = "", footer = "";
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(componentsJson) ? "[]" : componentsJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return (header, body, footer);
                foreach (var c in doc.RootElement.EnumerateArray())
                {
                    var type = c.TryGetProperty("type", out var t) ? t.GetString()?.ToUpperInvariant() : "";
                    var text = c.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : "";
                    if (type == "HEADER") header = text;
                    if (type == "BODY") body = text;
                    if (type == "FOOTER") footer = text;
                }
            }
            catch { /* ignore */ }
            return (header, body, footer);
        }

        private static string ApplyPlaceholders(string text, Dictionary<string, string> values)
        {
            return PlaceholderRegex.Replace(text ?? "", m =>
            {
                var key = "{{" + m.Groups[1].Value + "}}";
                return values.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : m.Value;
            });
        }

        private static string NormalizePlaceholder(string? ph)
        {
            ph = (ph ?? "").Trim();
            if (PlaceholderRegex.IsMatch(ph)) return ph;
            if (int.TryParse(ph, out var n)) return "{{" + n + "}}";
            return ph;
        }

        private static WhatsAppTemplateDto SanitizeTemplate(WhatsAppTemplateDto t) => new()
        {
            id = t.id,
            organisation_id = t.organisation_id,
            whatsapp_connection_id = t.whatsapp_connection_id,
            template_name = t.template_name,
            language_code = t.language_code,
            category = t.category,
            components_json = t.components_json,
            provider_template_id = t.provider_template_id,
            status = t.status,
            provider_status = t.provider_status,
            content = t.content,
            // never surface secrets
        };

        private static void ValidateUpsertBasics(WhatsAppCampaignUpsertReq req)
        {
            if (string.IsNullOrWhiteSpace(req.name)) throw new Exception("Campaign name is required.");
            if (req.name.Trim().Length > 200) throw new Exception("Campaign name is too long.");
            if (req.whatsapp_connection_id <= 0) throw new Exception("WhatsApp connection is required.");
            foreach (var m in req.variable_mapping ?? new List<WhatsAppCampaignVariableMap>())
            {
                if (string.Equals(m.source_type, "field", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(m.source_key) &&
                    !AllowedFieldKeys.Contains(m.source_key))
                {
                    throw new Exception($"Unsupported variable source '{m.source_key}'.");
                }
            }
        }

        private static WhatsAppCampaignAudienceConfig DeserializeAudience(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<WhatsAppCampaignAudienceConfig>(
                    string.IsNullOrWhiteSpace(json) ? "{}" : json) ?? new WhatsAppCampaignAudienceConfig();
            }
            catch { return new WhatsAppCampaignAudienceConfig(); }
        }

        private static List<WhatsAppCampaignVariableMap> DeserializeMappings(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<List<WhatsAppCampaignVariableMap>>(
                    string.IsNullOrWhiteSpace(json) ? "[]" : json) ?? new List<WhatsAppCampaignVariableMap>();
            }
            catch { return new List<WhatsAppCampaignVariableMap>(); }
        }

        private static WhatsAppCampaignDto ReadCampaign(DbDataReader reader) => new()
        {
            id = Convert.ToInt64(reader["id"]),
            organisation_id = Convert.ToInt64(reader["organisation_id"]),
            whatsapp_connection_id = Convert.ToInt64(reader["whatsapp_connection_id"]),
            message_template_id = reader["message_template_id"] == DBNull.Value ? null : Convert.ToInt64(reader["message_template_id"]),
            name = reader["name"]?.ToString() ?? "",
            description = reader["description"]?.ToString() ?? "",
            category = reader["category"]?.ToString() ?? WhatsAppConsentPurposes.Marketing,
            audience_configuration = reader["audience_configuration"]?.ToString() ?? "{}",
            variable_mapping = reader["variable_mapping"]?.ToString() ?? "[]",
            status = reader["status"]?.ToString() ?? WhatsAppCampaignStatuses.Draft,
            scheduled_at = reader["scheduled_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["scheduled_at"]),
            timezone = reader["timezone"]?.ToString() ?? "UTC",
            selected_count = reader["selected_count"] == DBNull.Value ? 0 : Convert.ToInt32(reader["selected_count"]),
            eligible_count = reader["eligible_count"] == DBNull.Value ? 0 : Convert.ToInt32(reader["eligible_count"]),
            excluded_count = reader["excluded_count"] == DBNull.Value ? 0 : Convert.ToInt32(reader["excluded_count"]),
            accepted_count = HasColumn(reader, "accepted_count") && reader["accepted_count"] != DBNull.Value ? Convert.ToInt32(reader["accepted_count"]) : 0,
            delivered_count = HasColumn(reader, "delivered_count") && reader["delivered_count"] != DBNull.Value ? Convert.ToInt32(reader["delivered_count"]) : 0,
            read_count = HasColumn(reader, "read_count") && reader["read_count"] != DBNull.Value ? Convert.ToInt32(reader["read_count"]) : 0,
            failed_count = HasColumn(reader, "failed_count") && reader["failed_count"] != DBNull.Value ? Convert.ToInt32(reader["failed_count"]) : 0,
            cancelled_count = HasColumn(reader, "cancelled_count") && reader["cancelled_count"] != DBNull.Value ? Convert.ToInt32(reader["cancelled_count"]) : 0,
            unknown_count = HasColumn(reader, "unknown_count") && reader["unknown_count"] != DBNull.Value ? Convert.ToInt32(reader["unknown_count"]) : 0,
            validation_summary = reader["validation_summary"]?.ToString() ?? "",
            validated_at = reader["validated_at"] == DBNull.Value ? null : Convert.ToDateTime(reader["validated_at"]),
            started_at = HasColumn(reader, "started_at") && reader["started_at"] != DBNull.Value ? Convert.ToDateTime(reader["started_at"]) : null,
            completed_at = HasColumn(reader, "completed_at") && reader["completed_at"] != DBNull.Value ? Convert.ToDateTime(reader["completed_at"]) : null,
            paused_at = HasColumn(reader, "paused_at") && reader["paused_at"] != DBNull.Value ? Convert.ToDateTime(reader["paused_at"]) : null,
            version = reader["version"] == DBNull.Value ? 1 : Convert.ToInt32(reader["version"]),
            created_by = reader["created_by"] == DBNull.Value ? null : Convert.ToInt64(reader["created_by"]),
            created_at = Convert.ToDateTime(reader["created_at"]),
            updated_at = Convert.ToDateTime(reader["updated_at"]),
            template_name = HasColumn(reader, "template_name") ? reader["template_name"]?.ToString() ?? "" : "",
            template_status = HasColumn(reader, "template_status") ? reader["template_status"]?.ToString() ?? "" : "",
            business_phone = HasColumn(reader, "business_phone") ? reader["business_phone"]?.ToString() ?? "" : "",
            waba_id = HasColumn(reader, "waba_id") ? reader["waba_id"]?.ToString() ?? "" : "",
        };

        private static bool HasColumn(DbDataReader reader, string name)
        {
            for (var i = 0; i < reader.FieldCount; i++)
                if (string.Equals(reader.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void MaybeSample(
            List<WhatsAppCampaignRecipientSample> samples,
            int limit,
            AudienceCandidate c,
            string phone,
            string eligibility,
            string reason)
        {
            if (samples.Count >= limit) return;
            samples.Add(new WhatsAppCampaignRecipientSample
            {
                display_name = c.display_name,
                phone_normalized = MaskPhone(phone),
                source_type = c.source_type,
                eligibility_status = eligibility,
                exclusion_reason = reason,
                enquiry_id = c.enquiry_id > 0 ? c.enquiry_id : null,
            });
        }

        private static void Bump(Dictionary<string, int> dict, string key)
        {
            dict.TryGetValue(key, out var n);
            dict[key] = n + 1;
        }

        private static string NormalizePhone(string? value)
        {
            var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
            if (digits.Length == 10) digits = "91" + digits;
            return digits;
        }

        private static string MaskPhone(string phone)
        {
            if (string.IsNullOrEmpty(phone) || phone.Length < 4) return phone ?? "";
            return new string('*', Math.Max(0, phone.Length - 4)) + phone[^4..];
        }

        private static bool IsMarketingPurpose(string purpose) =>
            string.Equals(NormalizePurpose(purpose), WhatsAppConsentPurposes.Marketing, StringComparison.OrdinalIgnoreCase);

        private static string NormalizePurpose(string purpose)
        {
            purpose = (purpose ?? "").Trim().ToLowerInvariant();
            return purpose switch
            {
                "utility" => WhatsAppConsentPurposes.Utility,
                "transactional" => WhatsAppConsentPurposes.Transactional,
                _ => WhatsAppConsentPurposes.Marketing,
            };
        }

        private static string Truncate(string value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..max];

        private long RequireOrg()
        {
            var orgId = _orgScope.ResolveAsync(0, requireClientsPermission: true).GetAwaiter().GetResult();
            if (orgId <= 0) throw new Exception("Organisation is required.");
            return orgId;
        }

        private long SafeUserId()
        {
            try { return _requestState.usercontext?.userid ?? 0; }
            catch { return 0; }
        }

        private sealed class AudienceCandidate
        {
            public string source_type { get; set; } = "";
            public long source_id { get; set; }
            public long customer_id { get; set; }
            public long enquiry_id { get; set; }
            public string display_name { get; set; } = "";
            public string phone { get; set; } = "";
            public string lead_name { get; set; } = "";
            public string owner_name { get; set; } = "";
            public string business_name { get; set; } = "";
            public string city { get; set; } = "";
            public string area { get; set; } = "";
            public string category { get; set; } = "";
            public string website { get; set; } = "";
        }

        private sealed record PreparedRecipient(
            AudienceCandidate Candidate,
            string Phone,
            string Eligibility,
            string Reason,
            string ProcessingStatus);

        private sealed record AudienceEvaluationResult(
            WhatsAppCampaignAudiencePreviewResult Preview,
            List<PreparedRecipient> Recipients,
            List<string> PhonesToAttest);
    }
}
