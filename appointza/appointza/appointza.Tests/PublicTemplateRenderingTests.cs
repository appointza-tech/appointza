using appointza.Controllers;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Utils;
using Xunit;

namespace appointza.Tests;

public class PublicTemplateRenderingTests
{
    [Fact]
    public void ContactForm_inject_preserves_numeric_org_id_without_regex_group_corruption()
    {
        var html = @"<html><body><section id=""contact""><form class=""az-form""><input type=""hidden"" name=""organisation_id"" value=""0"" /><button type=""submit"">Send</button></form></section></body></html>";
        var result = PublicTemplateContactForm.Inject(html, 35, "https://appointza.com");

        Assert.DoesNotContain("$135", result);
        Assert.Contains(@"name=""organisation_id"" value=""35""", result);
    }

    [Fact]
    public void BindTemplate_formats_event_date_time_free_amount_and_service_durations()
    {
        var template = @"
<section id=""services"">
{{#orgnaisatinservice}}<div><h3>{{Servicename}}</h3><span>{{timetaken}}</span><span>{{timetaken}} min</span></div>{{/orgnaisatinservice}}
</section>
<section id=""events"">
{{#events}}<div><h3>{{event_name}}</h3><p>₹{{entry_amount}}</p></div>{{/events}}
</section>
{{#hasphone}}<a href=""tel:{{locationdetail.mobile}}"">Call</a>{{/hasphone}}
{{#hasemail}}<a href=""mailto:{{organizationemail}}"">Mail</a>{{/hasemail}}";

        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Napz", notes = "Boutique stay" },
            locationdetail = new OrganisationLocation { id = 37, city = "Panruti", email = "", whatsapp_mobile = "" },
            orgnaisatinservice =
            [
                new OrganisationServices { id = 1, Servicename = "Quick", timetaken = 30, prize = 500, isactive = true },
                new OrganisationServices { id = 2, Servicename = "Full", timetaken = 60, prize = 1000, isactive = true },
            ],
            hospitality_rooms =
            [
                new OrganisationRoom { id = 10, room_number = "999", room_name = "Suite 999", status = "available" },
            ],
        };
        var org = new OrganisationDetail { organisationid = 35, organisationlocationid = 37, organisationname = "Napz", organisationnotes = "Boutique stay" };
        var events = new List<Event>
        {
            new()
            {
                id = 5,
                event_name = "Free Sunset Yoga",
                event_type = "single",
                event_date = new DateTime(2026, 12, 30),
                start_time = "18:00",
                end_time = "19:30",
                entry_amount = 0m,
                remainingslot = 20,
            },
        };

        var bound = OrganisationSiteController.BindTemplate(template, site, org, "https://appointza.com", "https://appointza.com", events, []);
        var finalized = OrganisationSiteController.FinalizePublicHtml(bound, "https://appointza.com", "https://appointza.com", 35, "Boutique stay");

        Assert.Contains("30 min", finalized);
        Assert.DoesNotContain("30 min min", finalized);
        Assert.Contains("1 hr", finalized);
        Assert.Contains("Free", finalized);
        Assert.DoesNotContain("₹0", finalized);
        Assert.Contains("30 Dec 2026", finalized);
        Assert.Contains("6:00 PM – 7:30 PM", finalized);
        Assert.DoesNotContain("href=\"tel:\"", finalized);
        Assert.DoesNotContain("href=\"mailto:\"", finalized);
    }

    [Fact]
    public void FinalizePublicHtml_strips_placeholder_about_testimonials_empty_links_and_broken_address_artifacts()
    {
        var html = @"
<section id=""about""><h2>About</h2><p>Write a short story about your business. What makes you different?</p></section>
<section id=""reviews""><div>Customer A</div><div>Customer B</div><div>Customer C</div></section>
<p>Experience the quiet rhythm of nature at .</p>
<p>, panruti/cuddalore</p>
<a href=""tel:"">Call</a>
<a href=""mailto: "">Email</a>
<img src=""https://appointza.com/api/Files/Get?id=104"" alt=""Logo"" />";

        var finalized = OrganisationSiteController.FinalizePublicHtml(html, "https://appointza.com", "https://appointza.com", 35, "");

        Assert.DoesNotContain("Write a short story", finalized);
        Assert.DoesNotContain("Customer A", finalized);
        Assert.Contains("the quiet rhythm of nature.", finalized);
        Assert.DoesNotContain("at .", finalized);
        Assert.Contains("<p>panruti/cuddalore</p>", finalized);
        Assert.DoesNotContain("tel:", finalized);
        Assert.DoesNotContain("mailto:", finalized);
        Assert.Contains("onerror=\"this.style.display='none'\"", finalized);
    }

    [Theory]
    [InlineData("/book")]
    [InlineData("/book-appointment/35/37")]
    [InlineData("/explore/organization/35")]
    [InlineData("/events")]
    [InlineData("/services")]
    [InlineData("/delete-account")]
    [InlineData("/template/12345678-1234-1234-1234-1234567890ab")]
    public void PublicSpaPaths_and_MarketingSpaRouting_allow_required_public_routes(string path)
    {
        Assert.True(PublicSpaPaths.IsAllowed(path));
        Assert.True(MarketingSpaRouting.IsKnownSpaPath(path));
    }

    [Fact]
    public void BindTemplate_renders_event_date_and_time_when_from_date_is_null_for_single_day_event()
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Appointza" },
            locationdetail = new OrganisationLocation { id = 37, name = "napz" },
        };
        var orgDetail = new OrganisationDetail { organisationid = 35, organisationname = "Appointza" };
        var events = new List<Event>
        {
            new()
            {
                id = 101,
                event_name = "QA Test Event",
                event_date = new DateTime(2026, 12, 30),
                from_date = null,
                start_time = "18:00",
                end_time = "19:00",
                entry_amount = 0,
                remainingslot = 10,
            }
        };
        var template = @"<section>{{#events}}<div><h3>{{event_name}}</h3><p>{{from_date}}</p><p>₹{{entry_amount}}</p></div>{{/events}}</section>";

        var rendered = OrganisationSiteController.BindTemplate(
            template, site, orgDetail, "https://appointza.com", "https://appointza.com", events, []);

        Assert.Contains("30 Dec 2026", rendered);
        Assert.Contains("6:00 PM – 7:00 PM", rendered);
        Assert.Contains("Free", rendered);
    }

    [Fact]
    public void BindTemplate_renders_live_rooms_and_hides_empty_packages_guest_services_gallery_and_reviews()
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Appointza" },
            locationdetail = new OrganisationLocation { id = 37, name = "napz", images_json = "[]" },
            hospitality_rooms =
            [
                new appointza.Models.Hospitality.OrganisationRoom
                {
                    id = 1,
                    room_number = "999",
                    room_name = "Hill View Suite",
                    room_type = "suite",
                    status = "available",
                    isactive = true,
                    pricing = new appointza.Models.Hospitality.RoomPricingData { price_per_night = 2500 },
                    booking_rules = new appointza.Models.Hospitality.RoomBookingRulesData { room_code = "room-999", description = "Sunny balcony" },
                }
            ],
            hospitality_profile = new()
            {
                packages = [],
                guest_services = [],
            },
        };
        var orgDetail = new OrganisationDetail { organisationid = 35, organisationname = "Appointza" };
        var template = @"
<section id=""rooms""><h2>Our rooms</h2>{{#rooms}}<article><h3>{{room.name}}</h3><p>{{room.description}}</p><a href=""{{ROOM_BOOK_URL}}"">Book</a></article>{{/rooms}}</section>
<section id=""packages""><h2>Curated escapes</h2>{{#packages}}<div>{{package.name}}</div>{{/packages}}</section>
<section id=""guest-services""><h2>Guest services</h2>{{#guest_services}}<div>{{guest_service.name}}</div>{{/guest_services}}</section>
<section id=""gallery""><h2>Gallery</h2>{{#locationimages}}<img src=""{{IMAGE_URL}}"" />{{/locationimages}}</section>
<section id=""reviews""><h2>Reviews</h2>{{#reviews}}<div>{{comment}}</div>{{/reviews}}</section>";

        var rendered = OrganisationSiteController.BindTemplate(
            template, site, orgDetail, "https://appointza.com", "https://appointza.com", [], []);

        Assert.Contains("Hill View Suite", rendered);
        Assert.Contains("Sunny balcony", rendered);
        Assert.Contains("room-999", rendered);
        Assert.DoesNotContain("Curated escapes", rendered);
        Assert.DoesNotContain("Guest services", rendered);
        Assert.DoesNotContain("Gallery", rendered);
        Assert.DoesNotContain("Reviews", rendered);
    }

    [Fact]
    public void FinalizePublicHtml_injects_scrolled_header_contrast_fix()
    {
        var html = @"<html><body><header style=""position:fixed;background:transparent"">Nav</header></body></html>";
        var finalized = OrganisationSiteController.FinalizePublicHtml(html, "https://appointza.com", "https://appointza.com", 35, "");

        Assert.Contains("appointza-scrolled-header-fix", finalized);
        Assert.Contains("az-header-scrolled", finalized);
    }

    [Fact]
    public void RequiresHospitality_matches_room_tokens_case_insensitively()
    {
        Assert.True(PublicTemplateContentRequirements.RequiresHospitality("<section>{{#ROOMS}}{{ROOM.NAME}}{{/ROOMS}}</section>"));
    }

    [Fact]
    public void BindTemplate_replaces_dead_booking_anchor_and_injects_missing_room_and_event_buttons()
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Napz" },
            locationdetail = new OrganisationLocation { id = 37, name = "napz" },
            hospitality_rooms =
            [
                new appointza.Models.Hospitality.OrganisationRoom
                {
                    id = 9,
                    room_number = "101",
                    room_name = "",
                    status = "available",
                    isactive = true,
                    pricing = new appointza.Models.Hospitality.RoomPricingData { price_per_night = 1500 },
                    booking_rules = new appointza.Models.Hospitality.RoomBookingRulesData { room_code = "room-101" },
                }
            ],
        };
        var orgDetail = new OrganisationDetail { organisationid = 35, organisationlocationid = 37, organisationname = "Napz" };
        var events = new List<Event>
        {
            new()
            {
                id = 12,
                event_name = "Weekend Retreat",
                event_date = new DateTime(2026, 12, 31),
                entry_amount = 500m,
            }
        };
        var html = @"<html><body><footer><a href=""#booking"">Book</a></footer></body></html>";

        var rendered = OrganisationSiteController.BindTemplate(
            html, site, orgDetail, "https://appointza.com", "https://appointza.com", events, []);

        Assert.DoesNotContain(@"href=""#booking""", rendered);
        Assert.Contains("/book?roomId=room-101&amp;organisationId=35&amp;locationId=37", rendered);
        Assert.Contains("/user/events/12/book", rendered);
    }

    [Fact]
    public void PriorityReports_order_StartDate_before_EndDate_and_normalize_room_status()
    {
        var reports = appointza.Services.ReportCatalogSeedService.BuildPriorityReports();
        var roomReport = reports.First(r => r.catalog_key == "fin_room_revenue");

        Assert.True(roomReport.parameters[0].parameter_name == "StartDate");
        Assert.True(roomReport.parameters[1].parameter_name == "EndDate");
        Assert.True(roomReport.parameters[0].sort_order < roomReport.parameters[1].sort_order);
        Assert.Contains("WHEN 'checked_out' THEN 'Completed'", roomReport.sql_query);
        Assert.Contains("Room ", roomReport.sql_query);
    }

    [Fact]
    public void BindTemplate_renders_guest_services_with_conditional_images_and_clean_prices()
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "Napz" },
            locationdetail = new OrganisationLocation { id = 37, name = "napz" },
            hospitality_profile = new()
            {
                guest_services =
                [
                    new()
                    {
                        id = "gs-1",
                        name = "Airport Pickup",
                        price = "500",
                        is_active = true,
                        image_url = "/api/Files/Get?id=202",
                    },
                    new()
                    {
                        id = "gs-2",
                        name = "Early Check-in",
                        price = "",
                        is_active = true,
                        image_url = "",
                    },
                ],
            },
        };
        var orgDetail = new OrganisationDetail { organisationid = 35, organisationlocationid = 37, organisationname = "Napz" };
        var template = @"
{{#hasguestservices}}
<section id=""guest-services"">
  {{#guest_services}}
  <article>
    {{#guest_image}}<div class=""appointza-guest-service-media""><img src=""{{guest.image_url}}"" alt=""{{guest.name}}"" /></div>{{/guest_image}}
    <h3>{{guest.name}}</h3>
    <p>₹{{guest.price}}</p>
  </article>
  {{/guest_services}}
</section>
{{/hasguestservices}}";

        var rendered = OrganisationSiteController.BindTemplate(
            template, site, orgDetail, "https://api.appointza.com", "https://appointza.com", [], []);

        Assert.Contains("https://api.appointza.com/api/Files/Get?id=202", rendered);
        Assert.Contains("₹500", rendered);
        Assert.Contains("Early Check-in", rendered);
        Assert.Contains("Complimentary", rendered);
        Assert.DoesNotContain(@"src=""""", rendered);
        Assert.True(PublicTemplateContentRequirements.RequiresHospitality("<section>{{#hasguestservices}}{{guest.name}}{{/hasguestservices}}</section>"));
    }
}
