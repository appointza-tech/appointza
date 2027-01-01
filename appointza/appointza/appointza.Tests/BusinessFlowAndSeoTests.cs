using System.Security.Cryptography;
using System.Text;
using appointza.Middlewares;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using Xunit;

namespace appointza.Tests;

public class BusinessFlowAndSeoTests
{
    [Theory]
    [InlineData("CONFIRMED", true, true)]
    [InlineData("PENDING", true, true)]
    [InlineData("CANCELLED", true, false)]
    [InlineData("NO_SHOW", true, false)]
    [InlineData("NOSHOW", true, false)]
    [InlineData("CONFIRMED", false, false)]
    public void OccupiesBookingSlot_ExcludesCancelledAndNoShow(string status, bool active, bool expected)
    {
        var appt = new Appoinment { isactive = active, statuscode = status };
        Assert.Equal(expected, AppoinmentService.OccupiesBookingSlot(appt));
    }

    [Fact]
    public void VerifyWebhookSignature_ValidatesHmacSha256()
    {
        const string secret = "test_webhook_secret_123";
        const string payload = "{\"event\":\"payment.captured\",\"payload\":{}}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var expectedSig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

        Assert.True(PaymentService.VerifyWebhookSignature(payload, expectedSig, secret));
        Assert.False(PaymentService.VerifyWebhookSignature(payload + " ", expectedSig, secret));
        Assert.False(PaymentService.VerifyWebhookSignature(payload, expectedSig, "wrong_secret"));
        Assert.False(PaymentService.VerifyWebhookSignature(payload, "", secret));
    }

    [Theory]
    [InlineData("appointza.com", false)]
    [InlineData("www.appointza.com", false)]
    [InlineData("napz.appointza.com", false)]
    [InlineData("localhost", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("myhomestay.in", true)]
    [InlineData("www.myhomestay.in", true)]
    public void IsCustomDomainHost_DistinguishesExternalDomains(string host, bool expected)
    {
        Assert.Equal(expected, SubdomainHelper.IsCustomDomainHost(host));
    }

    [Fact]
    public void BuildSitemapXml_IncludesMarketingAndPublishedBusinessSites()
    {
        var sites = new[]
        {
            ("kodaihill", "1afeae5a-0000-0000-0000-000000000001", (DateTime?)new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc)),
            ("kodaihill", "1afeae5a-0000-0000-0000-000000000001", (DateTime?)new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc)),
        };
        var xml = MarketingHtmlMiddleware.BuildSitemapXml(sites, new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc));

        Assert.Contains("<loc>https://appointza.com/</loc>", xml);
        Assert.Contains("<loc>https://appointza.com/plans</loc>", xml);
        Assert.Contains("<loc>https://appointza.com/demo</loc>", xml);
        Assert.Contains("<loc>https://appointza.com/template/1afeae5a-0000-0000-0000-000000000001</loc>", xml);
        Assert.Contains("<loc>https://kodaihill.appointza.com/</loc>", xml);
        // Deduplicated
        Assert.Equal(1, xml.Split("https://kodaihill.appointza.com/").Length - 1);
    }

    [Fact]
    public void PublicHtmlVersionKey_ChangesWhenHospitalityProfileChanges()
    {
        var site = new Sitedetails
        {
            locationdetail = new OrganisationLocation { id = 10, modifiedon = new DateTime(2026, 12, 1) },
            organisationdetail = new Organisation { id = 5, modifiedon = new DateTime(2026, 12, 1) },
            hospitality_profile = new OrganisationHospitalityProfile { cancellation_policy = "Free 24h" }
        };
        var key1 = PublicHtmlVersionKey.Build(site, Array.Empty<Event>());
        site.hospitality_profile.cancellation_policy = "Free 48h";
        var key2 = PublicHtmlVersionKey.Build(site, Array.Empty<Event>());
        Assert.NotEqual(key1, key2);
    }
}
