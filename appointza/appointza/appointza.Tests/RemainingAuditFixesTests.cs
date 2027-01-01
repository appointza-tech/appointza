using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.Extensions.Caching.Memory;

namespace appointza.Tests
{
    public class RemainingAuditFixesTests
    {
        [Fact]
        public void Public_listing_filter_hides_known_test_rows()
        {
            Assert.True(PublicListingFilter.IsHiddenOrganisation(0, "Test1"));
            Assert.True(PublicListingFilter.IsHiddenOrganisation(0, "Test2"));
            Assert.True(PublicListingFilter.IsHiddenService("QA Haircut"));
            Assert.True(PublicListingFilter.IsHiddenService("Online Booking Website"));
            Assert.True(PublicListingFilter.IsHiddenCategory("Lead Intelligence Field"));
            Assert.False(PublicListingFilter.IsHiddenOrganisation(35, "napz"));
            Assert.False(PublicListingFilter.IsHiddenService("Haircut"));
        }

        [Fact]
        public void Inr_formatter_uses_rupee_and_indian_grouping()
        {
            Assert.Equal("₹1,800", InrFormatter.Format(1800));
            Assert.Equal("₹1,00,000", InrFormatter.Format(100000));
            Assert.Equal("—", InrFormatter.FormatOrDash(0));
        }

        [Fact]
        public void Public_html_injects_rooms_nav_and_rewrites_dead_book_links()
        {
            var html = PublicSiteDisplay.InjectOfferingNavLinks(
                "<header><nav><a href=\"#services\">Services</a></nav></header><section id=\"rooms\"></section>",
                hasRooms: true,
                hasEvents: false);
            Assert.Contains("href=\"#rooms\"", html);

            var booked = PublicSiteDisplay.RewriteDeadBookAnchors(
                "<a href=\"#book\">Book</a><a href=\"#\">Book now</a>",
                "https://appointza.com/book?organisationId=35&locationId=37");
            Assert.DoesNotContain("href=\"#book\"", booked);
            Assert.Contains("/book?organisationId=35&locationId=37", booked);
        }

        [Fact]
        public void Home_prerender_is_served_for_root()
        {
            var wwwroot = Path.Combine(Path.GetTempPath(), "appointza-home-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(wwwroot);
            File.WriteAllText(Path.Combine(wwwroot, "index.html"), "<html></html>");
            try
            {
                Assert.Equal("index.html", MarketingSpaRouting.PrerenderedIndexRelative("/", wwwroot));
            }
            finally
            {
                Directory.Delete(wwwroot, true);
            }
        }

        [Fact]
        public async Task Public_org_cache_is_memory_only()
        {
            var cache = new PublicOrgCache(new MemoryCache(new MemoryCacheOptions()));
            await cache.SetAsync(PublicOrgCache.SiteKey("napz"), new PublicSiteLocationResolve
            {
                id = 37,
                organisationid = 35,
                orgloctempid = "guid",
            });
            var hit = await cache.GetAsync<PublicSiteLocationResolve>(PublicOrgCache.SiteKey("napz"));
            Assert.NotNull(hit);
            Assert.Equal(37, hit!.id);
            await cache.InvalidateSlugAsync("napz");
            Assert.Null(await cache.GetAsync<PublicSiteLocationResolve>(PublicOrgCache.SiteKey("napz")));
        }
    }
}
