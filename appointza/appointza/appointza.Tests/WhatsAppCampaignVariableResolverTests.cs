using appointza.Models;
using appointza.Services;
using Xunit;

namespace appointza.Tests;

public class WhatsAppCampaignVariableResolverTests
{
    [Fact]
    public void Resolve_UsesFallback_WhenLeadFieldMissing_NeverEmpty()
    {
        var mappings = new List<WhatsAppCampaignVariableMap>
        {
            new()
            {
                placeholder = "{{1}}",
                source_type = "field",
                source_key = "lead_name",
                fallback_value = "there",
            },
            new()
            {
                placeholder = "{{2}}",
                source_type = "field",
                source_key = "business_name",
                fallback_value = "your property",
            },
        };

        var fields = WhatsAppCampaignVariableResolver.LeadFieldBag(
            name: "",
            ownerName: "",
            businessName: "",
            city: "Chennai",
            mobile: "9876543210");

        var resolved = WhatsAppCampaignVariableResolver.Resolve(
            mappings, fields, customerName: "", phone: "919876543210", organisationName: "Org");

        Assert.Equal("there", resolved["{{1}}"]);
        Assert.Equal("your property", resolved["{{2}}"]);
        Assert.False(string.IsNullOrWhiteSpace(resolved["{{1}}"]));
        Assert.False(string.IsNullOrWhiteSpace(resolved["{{2}}"]));
    }

    [Fact]
    public void ValidateMappings_RequiresFallback_ForLeadFields()
    {
        var mappings = new List<WhatsAppCampaignVariableMap>
        {
            new()
            {
                placeholder = "{{1}}",
                source_type = "field",
                source_key = "lead_name",
                fallback_value = "",
            },
        };

        var errors = WhatsAppCampaignVariableResolver.ValidateMappingsRequireFallback(
            mappings, "Hi {{1}}");

        Assert.Contains(errors, e => e.Contains("Fallback", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LeadFieldBag_NormalizesIndianPhone()
    {
        var fields = WhatsAppCampaignVariableResolver.LeadFieldBag(mobile: "98765-43210");
        Assert.Equal("919876543210", fields["phone"]);
    }
}
