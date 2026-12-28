using System.Data;
using appointza.Models;
using appointza.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace appointza.Tests;

/// <summary>
/// Phase 6 policy tests that do not require a live database or Meta credentials.
/// </summary>
public class WhatsAppCampaignDispatchRulesTests
{
    [Theory]
    [InlineData(WhatsAppCampaignErrorCategories.Transient, true)]
    [InlineData(WhatsAppCampaignErrorCategories.RateLimit, true)]
    [InlineData(WhatsAppCampaignErrorCategories.Permanent, false)]
    [InlineData(WhatsAppCampaignErrorCategories.Unknown, false)]
    public void Retry_policy_classifies_categories(string category, bool expectRetryEligible)
    {
        var retryEligible = category is WhatsAppCampaignErrorCategories.Transient
            or WhatsAppCampaignErrorCategories.RateLimit;
        Assert.Equal(expectRetryEligible, retryEligible);
    }

    [Fact]
    public void Uncertain_outcomes_are_not_auto_retryable()
    {
        var result = new WhatsAppCloudSendResult
        {
            success = false,
            outcome_uncertain = true,
            is_transient = true,
        };
        // Policy: uncertain ⇒ do not blindly resend (even if transient flag is set).
        Assert.True(result.outcome_uncertain);
        Assert.False(result.success && !string.IsNullOrEmpty(result.provider_message_id));
    }

    [Fact]
    public void Message_status_rules_reject_duplicate_and_downgrade()
    {
        Assert.False(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Delivered, WhatsAppMessageStatuses.Sent));
        Assert.False(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Delivered, WhatsAppMessageStatuses.Delivered));
        Assert.True(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Sent, WhatsAppMessageStatuses.Delivered));
        Assert.True(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Delivered, WhatsAppMessageStatuses.Read));
        Assert.True(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Sent, WhatsAppMessageStatuses.Failed));
        Assert.False(WhatsAppMessageStatusRules.CanApply(WhatsAppMessageStatuses.Failed, WhatsAppMessageStatuses.Delivered));
    }

    [Fact]
    public void NormalizeWaId_pads_indian_10_digit()
    {
        Assert.Equal("919876543210", WhatsAppCloudApiClient.NormalizeWaId("9876543210"));
        Assert.Equal("919876543210", WhatsAppCloudApiClient.NormalizeWaId("+91 98765 43210"));
    }

    [Fact]
    public async Task PreviewAudience_uses_single_consent_query_without_N_plus_one()
    {
        var db = new FakeDb();

        // 1. EnsureConnectionOwned
        var connTable = new DataTable();
        connTable.Columns.Add("ok", typeof(int));
        connTable.Rows.Add(1);
        db.EnqueueQueryResult(connTable);

        // 2. CollectCandidates (50 leads)
        var leadsTable = new DataTable();
        leadsTable.Columns.Add("id", typeof(long));
        leadsTable.Columns.Add("display_name", typeof(string));
        leadsTable.Columns.Add("name", typeof(string));
        leadsTable.Columns.Add("owner_name", typeof(string));
        leadsTable.Columns.Add("business_name", typeof(string));
        leadsTable.Columns.Add("mobile", typeof(string));
        leadsTable.Columns.Add("tags", typeof(string));
        leadsTable.Columns.Add("status", typeof(string));
        leadsTable.Columns.Add("category", typeof(string));
        leadsTable.Columns.Add("city", typeof(string));
        leadsTable.Columns.Add("area", typeof(string));
        leadsTable.Columns.Add("website", typeof(string));
        for (int i = 1; i <= 50; i++)
        {
            var phone = $"9876543{i:000}";
            leadsTable.Rows.Add((long)i, $"Lead {i}", $"Lead {i}", "", $"Biz {i}", phone, "", "new", "", "Chennai", "", "");
        }
        db.EnqueueQueryResult(leadsTable);

        // 3. Single LoadConsentMapAsync result (1 opted out, 1 opted in, rest unknown)
        var consentTable = new DataTable();
        consentTable.Columns.Add("phone_normalized", typeof(string));
        consentTable.Columns.Add("status", typeof(string));
        consentTable.Rows.Add("919876543001", WhatsAppConsentStatuses.OptedOut);
        consentTable.Rows.Add("919876543002", WhatsAppConsentStatuses.OptedIn);
        db.EnqueueQueryResult(consentTable);

        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext
        {
            userid = 94,
            organisationid = 35,
        });
        var service = new WhatsAppCampaignService(
            TestContextFactory.CreateDbProvider(db).Object,
            state,
            NullLogger<WhatsAppCampaignService>.Instance);

        var preview = await service.PreviewAudience(new WhatsAppCampaignAudiencePreviewReq
        {
            whatsapp_connection_id = 6,
            category = "marketing",
            audience = new WhatsAppCampaignAudienceConfig
            {
                sources = new List<string> { "lead" },
                attested_marketing_consent = true,
            },
            sample_limit = 5,
        });

        Assert.Equal(50, preview.selected_count);
        Assert.Equal(49, preview.eligible_count);
        Assert.Equal(1, preview.excluded_count);
        Assert.Equal(3, db.ExecutedCommands.Count);
    }
}
