using appointza.Models;
using appointza.Services;
using Xunit;

namespace appointza.Tests;

public class WhatsAppTemplateMappingHelperTests
{
    [Fact]
    public void Normalize_defaults_unmapped_slots_to_lead_and_business()
    {
        var maps = WhatsAppTemplateMappingHelper.Normalize(
            Array.Empty<WhatsAppTemplateVariableMapping>(),
            new[] { 1, 2 });

        Assert.Equal("lead_name", maps[0].mapping_key);
        Assert.Equal("business_name", maps[1].mapping_key);
    }

    [Fact]
    public void ResolveBodyParameters_uses_saved_mapping_and_allows_override()
    {
        var json = """
            [{"index":1,"placeholder":"{{1}}","mapping_key":"lead_name"},
             {"index":2,"placeholder":"{{2}}","mapping_key":"city"}]
            """;
        var fields = WhatsAppCampaignVariableResolver.LeadFieldBag(
            name: "Priya",
            businessName: "Kavi",
            city: "Chennai",
            mobile: "9876543210");

        var auto = WhatsAppTemplateMappingHelper.ResolveBodyParameters(
            json, "[]", "Hi {{1}} from {{2}}", fields, "Priya", "919876543210", "Appointza");
        Assert.Equal(new[] { "Priya", "Chennai" }, auto);

        var overridden = WhatsAppTemplateMappingHelper.ResolveBodyParameters(
            json, "[]", "Hi {{1}} from {{2}}", fields, "Priya", "919876543210", "Appointza",
            new[] { "Priya", "Madurai" });
        Assert.Equal(new[] { "Priya", "Madurai" }, overridden);
    }

    [Fact]
    public void CorrectMappingKey_maps_stay_outreach_property_and_city()
    {
        var day1 = "Hi {{1}}, saw {{2}} on Google Maps. Want to see a 1-minute sample for {{2}}?";
        Assert.Equal("customer_name", WhatsAppTemplateMappingHelper.CorrectMappingKey(1, "customer_name", day1));
        Assert.Equal("business_name", WhatsAppTemplateMappingHelper.CorrectMappingKey(2, "organisation_name", day1));

        var day12 = "Hi {{1}}, travellers searching stays in {{2}} on Google Maps trust listings. want me to set up {{3}}'s link?";
        Assert.Equal("city", WhatsAppTemplateMappingHelper.CorrectMappingKey(2, "organisation_name", day12));
        Assert.Equal("business_name", WhatsAppTemplateMappingHelper.CorrectMappingKey(3, "booking_datetime", day12));
    }

    [Fact]
    public void RenderBody_replaces_placeholders_with_values()
    {
        var rendered = WhatsAppTemplateMappingHelper.RenderBody(
            "Hi {{1}}, saw {{2}} on Google Maps. Sample for {{2}}?",
            new[] { "Priya", "7 Hills Service Apartments" });
        Assert.Equal(
            "Hi Priya, saw 7 Hills Service Apartments on Google Maps. Sample for 7 Hills Service Apartments?",
            rendered);
        Assert.DoesNotContain("{{1}}", rendered);
    }
}
