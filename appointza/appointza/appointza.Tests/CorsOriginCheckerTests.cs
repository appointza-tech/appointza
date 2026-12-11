using appointza.Utils;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;

namespace appointza.Tests;

public class CorsOriginCheckerTests
{
    private static CorsOriginChecker CreateChecker(
        string[]? extraOrigins = null,
        string[]? allowedHosts = null,
        string environmentName = "Production")
    {
        var values = new Dictionary<string, string?>
        {
            ["ApplicationSettings:postgresqlconnection"] = "",
        };

        if (extraOrigins != null)
        {
            for (var i = 0; i < extraOrigins.Length; i++)
                values[$"Cors:ExtraOrigins:{i}"] = extraOrigins[i];
        }

        if (allowedHosts != null)
        {
            for (var i = 0; i < allowedHosts.Length; i++)
                values[$"Cors:AllowedHosts:{i}"] = allowedHosts[i];
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        return new CorsOriginChecker(
            config,
            new MemoryCache(new MemoryCacheOptions()),
            new TestHostEnvironment(environmentName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("https://evil.example")]
    [InlineData("https://evilappointza.com")]
    [InlineData("https://appointza.com.evil.example")]
    [InlineData("http://appointza.com")]
    [InlineData("http://www.appointza.com")]
    [InlineData("http://napz.appointza.com")]
    public void IsAllowed_refuses_hostile_or_insecure_origins(string? origin)
    {
        var checker = CreateChecker();
        Assert.False(checker.IsAllowed(origin));
    }

    [Theory]
    [InlineData("https://appointza.com")]
    [InlineData("https://www.appointza.com")]
    [InlineData("https://napz.appointza.com")]
    [InlineData("https://foo.bar.appointza.com")]
    [InlineData("capacitor://localhost")]
    [InlineData("ionic://localhost")]
    [InlineData("https://localhost")]
    [InlineData("http://localhost")]
    [InlineData("http://localhost:5173")]
    [InlineData("http://127.0.0.1:5000")]
    [InlineData("http://app.localhost:3000")]
    public void IsAllowed_allows_known_good_origins(string origin)
    {
        var checker = CreateChecker();
        Assert.True(checker.IsAllowed(origin));
    }

    [Fact]
    public void IsAllowed_allows_extra_origin_from_config()
    {
        var checker = CreateChecker(extraOrigins: new[] { "https://partner.example" });
        Assert.True(checker.IsAllowed("https://partner.example"));
        Assert.False(checker.IsAllowed("https://other.example"));
    }

    [Fact]
    public void IsAllowed_allows_configured_host_over_https()
    {
        var checker = CreateChecker(allowedHosts: new[] { "book.customsalon.com" });
        Assert.True(checker.IsAllowed("https://book.customsalon.com"));
        Assert.False(checker.IsAllowed("http://book.customsalon.com"));
    }

    [Theory]
    [InlineData("napz", false)]
    [InlineData("customsalon.com", true)]
    [InlineData("https://www.customsalon.com/path", true)]
    [InlineData("not a host", false)]
    public void ExtractHostnameCandidates_only_accepts_hostname_like_values(string input, bool expectAny)
    {
        var hosts = CorsOriginChecker.ExtractHostnameCandidates(input).ToList();
        if (expectAny)
            Assert.NotEmpty(hosts);
        else
            Assert.Empty(hosts);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string environmentName) => EnvironmentName = environmentName;

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "appointza.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
