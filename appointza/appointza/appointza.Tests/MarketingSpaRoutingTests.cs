using appointza.Utils;

namespace appointza.Tests;

public class MarketingSpaRoutingTests
{
    [Theory]
    [InlineData("appointza.com")]
    [InlineData("www.appointza.com")]
    [InlineData("APPOINTZA.COM")]
    [InlineData("www.appointza.com:443")]
    public void IsMainMarketingHost_accepts_apex_and_www(string host)
    {
        Assert.True(MarketingSpaRouting.IsMainMarketingHost(host));
    }

    [Theory]
    [InlineData("napz.appointza.com")]
    [InlineData("salon.appointza.com")]
    [InlineData("evil.example")]
    public void IsMainMarketingHost_rejects_non_marketing_hosts(string host)
    {
        Assert.False(MarketingSpaRouting.IsMainMarketingHost(host));
    }

    [Theory]
    [InlineData("/privacy")]
    [InlineData("/terms")]
    [InlineData("/delete-account")]
    [InlineData("/deleteaccount")]
    [InlineData("/DELETE-ACCOUNT")]
    [InlineData("/plans")]
    public void IsKnownSpaPath_allows_public_legal_and_marketing_routes(string path)
    {
        Assert.True(MarketingSpaRouting.IsKnownSpaPath(path));
    }

    [Theory]
    [InlineData("/this-page-does-not-exist")]
    [InlineData("/random-slug")]
    public void IsKnownSpaPath_rejects_unknown_apex_paths(string path)
    {
        Assert.False(MarketingSpaRouting.IsKnownSpaPath(path));
    }

    [Fact]
    public void NormalizeMarketingPath_trims_query_hash_and_trailing_slash()
    {
        Assert.Equal("/delete-account", MarketingSpaRouting.NormalizeMarketingPath("/delete-account/"));
        Assert.Equal("/delete-account", MarketingSpaRouting.NormalizeMarketingPath("/delete-account?x=1"));
        Assert.Equal("/delete-account", MarketingSpaRouting.NormalizeMarketingPath("/delete-account#section"));
        Assert.Equal("/", MarketingSpaRouting.NormalizeMarketingPath("/"));
    }

    [Fact]
    public void PrerenderedIndexRelative_returns_shell_when_file_exists()
    {
        var root = Path.Combine(Path.GetTempPath(), "appointza-marketing-spa-" + Guid.NewGuid().ToString("N"));
        var shellDir = Path.Combine(root, "delete-account");
        Directory.CreateDirectory(shellDir);
        File.WriteAllText(Path.Combine(shellDir, "index.html"), "<html>delete-account</html>");

        try
        {
            Assert.Equal(
                "delete-account/index.html",
                MarketingSpaRouting.PrerenderedIndexRelative("/delete-account", root));
            Assert.Equal(
                "delete-account/index.html",
                MarketingSpaRouting.PrerenderedIndexRelative("/delete-account/", root));
            Assert.Null(MarketingSpaRouting.PrerenderedIndexRelative("/terms", root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
