using appointza.Controllers;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;

namespace appointza.Tests;

public class AuditRegressionTests
{
    static OrganisationRoom NapzRoom103() => new()
    {
        capacity = new RoomCapacityData { total_guests = 2, extra_beds_allowed = 0 },
        pricing = new RoomPricingData { price_per_night = 1800, weekend_price = 2200 },
    };

    static HospitalityPackage WeekendGetaway() => new()
    {
        id = "e2bc9c46",
        name = "Weekend Getaway",
        price = "3999",
        description = "2 nights",
        kind = "stay",
        is_active = true,
        minimum_nights = 1,
        max_guests = 2,
    };

    [Fact]
    public void Package_covers_stated_nights_and_charges_extra_nights_at_room_rate()
    {
        var room = NapzRoom103();
        var packages = new[] { WeekendGetaway() };

        var twoNight = HospitalityBookingCalculator.Compute(
            new DateOnly(2027, 1, 8), // Friday
            new DateOnly(2027, 1, 10),
            persons: 2,
            extraBeds: 0,
            room: room,
            packages: packages,
            packageIds: ["e2bc9c46"]);
        Assert.Equal(2, twoNight.nights);
        Assert.Equal(3999, twoNight.packages_total);
        Assert.Equal(0, twoNight.room_total);
        Assert.Equal(3999, twoNight.total);

        // 4-14 Jan 2027 = 10 nights. Package covers 2; extra 8 nights use weekday/weekend rates.
        var tenNight = HospitalityBookingCalculator.Compute(
            new DateOnly(2027, 1, 4), // Monday
            new DateOnly(2027, 1, 14),
            persons: 2,
            extraBeds: 0,
            room: room,
            packages: packages,
            packageIds: ["e2bc9c46"]);
        Assert.Equal(10, tenNight.nights);
        Assert.Equal(3999, tenNight.packages_total);
        Assert.True(tenNight.room_total > 0);
        Assert.Equal(3999 + tenNight.room_total, tenNight.total);
        Assert.NotEqual(3999, tenNight.total);
    }

    [Fact]
    public void Package_rejects_stays_shorter_than_stated_nights()
    {
        var ex = Assert.Throws<ArgumentException>(() => HospitalityBookingCalculator.Compute(
            new DateOnly(2027, 1, 5),
            new DateOnly(2027, 1, 6),
            persons: 2,
            extraBeds: 0,
            room: NapzRoom103(),
            packages: [WeekendGetaway()],
            packageIds: ["e2bc9c46"]));
        Assert.Contains("at least 2", ex.Message);
    }

    [Fact]
    public void Package_enforces_maximum_nights_when_set()
    {
        var package = WeekendGetaway();
        package.maximum_nights = 3;
        var ex = Assert.Throws<ArgumentException>(() => HospitalityBookingCalculator.Compute(
            new DateOnly(2027, 1, 8),
            new DateOnly(2027, 1, 12),
            persons: 2,
            extraBeds: 0,
            room: NapzRoom103(),
            packages: [package],
            packageIds: ["e2bc9c46"]));
        Assert.Contains("at most 3", ex.Message);
    }

    [Fact]
    public void Extra_package_nights_keep_friday_saturday_sunday_weekend_rates()
    {
        // Fri 8 Jan 2027 check-in, package covers Fri+Sat; extra night Sunday 10 Jan is weekend 2200.
        var quote = HospitalityBookingCalculator.Compute(
            new DateOnly(2027, 1, 8),
            new DateOnly(2027, 1, 11),
            persons: 2,
            extraBeds: 0,
            room: NapzRoom103(),
            packages: [WeekendGetaway()],
            packageIds: ["e2bc9c46"]);
        Assert.Equal(3, quote.nights);
        Assert.Equal(2200, quote.room_total);
        Assert.Equal(1, quote.weekend_nights);
        Assert.Equal(6199, quote.total);
    }

    [Fact]
    public void Past_slots_are_not_available()
    {
        var slots = new List<Appoinment>
        {
            new()
            {
                appoinmentdate = new DateTime(2026, 12, 30),
                fromtime = new TimeSpan(9, 0, 0),
                statuscode = "Available",
                remaining = 1,
                is_within_booking_window = true,
            },
        };
        // 31 Dec 2026 12:00 UTC = 17:30 IST
        OrganisationServiceTimingService.ApplyPastSlotAvailability(slots, new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
        Assert.Equal("Past", slots[0].statuscode);
        Assert.Equal(0, slots[0].remaining);
        Assert.False(slots[0].is_within_booking_window);
    }

    [Fact]
    public void Occupying_statuses_block_overlap_including_inconsistent_closed_reserved()
    {
        var reserved = new RoomStayRecord
        {
            booking_id = "A",
            check_in = "2026-11-28",
            check_out = "2026-11-29",
            status = "reserved",
            closed = true,
        };
        Assert.True(RoomStayHistory.IsOccupyingStay(reserved));

        var checkedOut = new RoomStayRecord
        {
            booking_id = "B",
            check_in = "2026-11-28",
            check_out = "2026-11-29",
            status = "checked_out",
            closed = true,
        };
        Assert.False(RoomStayHistory.IsOccupyingStay(checkedOut));

        var confirmed = new RoomStayRecord
        {
            booking_id = "C",
            check_in = "2026-11-28",
            check_out = "2026-11-29",
            status = "confirmed",
        };
        var checkedIn = new RoomStayRecord
        {
            booking_id = "D",
            check_in = "2026-11-28",
            check_out = "2026-11-29",
            status = "checked_in",
        };
        Assert.True(RoomStayHistory.HasOverlappingOccupyingStays([confirmed, checkedIn]));
        Assert.False(RoomStayHistory.HasOverlappingOccupyingStays([checkedOut, confirmed]));
    }

    [Fact]
    public void Food_item_model_keeps_image_url()
    {
        var item = new HospitalityFoodItem { title = "Masala Dosa", image_url = "/api/Files/Get?id=113" };
        var json = System.Text.Json.JsonSerializer.Serialize(item);
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<HospitalityFoodItem>(json);
        Assert.Equal("/api/Files/Get?id=113", roundTrip?.image_url);
    }

    [Fact]
    public void BindTemplate_inserts_guest_service_image_once_and_uses_location_display_name()
    {
        var site = new Sitedetails
        {
            organisationdetail = new Organisation { id = 35, name = "APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED" },
            locationdetail = new OrganisationLocation { id = 37, name = "napz", organisationid = 35 },
            hospitality_rooms = [new OrganisationRoom { id = 103, room_number = "103", isactive = true, status = "available" }],
            hospitality_profile = new()
            {
                guest_services =
                [
                    new()
                    {
                        id = "gs-1",
                        name = "Pickup",
                        price = "500",
                        category = "other",
                        is_active = true,
                        image_url = "/api/Files/Get?id=121",
                    },
                ],
                packages =
                [
                    new() { id = "p1", name = "Weekend Getaway", price = "3999", is_active = true },
                ],
                nearby_places =
                [
                    new() { name = "Sivan Kovil", distance = "2", travel_time = "5", map_url = "" },
                ],
            },
        };
        var orgDetail = new OrganisationDetail
        {
            organisationid = 35,
            organisationlocationid = 37,
            organisationname = "APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED",
        };
        var template = @"
<header>{{organisationdetail.name}}</header>
<nav><a href=""#events"">Experiences</a><a href=""/book-appointment/35/37"">Book a stay →</a></nav>
<section id=""services""></section>
{{#guest_services}}<article class=""card guest-service-card""><div class=""card-body""><h3>{{guest.name}}</h3><p>{{guest.price}}</p><span>{{guest.category}}</span></div></article>{{/guest_services}}
{{#packages}}<div>{{package.price}}</div>{{/packages}}
{{#nearby_places}}<article class=""nearby-card""><span>📍</span><div>{{place.name}} {{place.distance}} · {{place.travel_time}} <a href=""{{place.map_url}}"">View map</a></div></article>{{/nearby_places}}
";
        var rendered = OrganisationSiteController.BindTemplate(
            template, site, orgDetail, "https://appointza.com", "https://appointza.com", [], []);

        Assert.Contains("napz", rendered);
        Assert.DoesNotContain("APPOINTZA TECHNOLOGY", rendered);
        Assert.Equal(1, CountOccurrences(rendered, "appointza-guest-service-media"));
        Assert.Contains("₹500", rendered);
        Assert.Contains("₹3,999", rendered);
        Assert.DoesNotContain(">other<", rendered);
        Assert.Contains("2 km", rendered);
        Assert.Contains("5 min", rendered);
        Assert.DoesNotContain("View map", rendered);
        Assert.Contains("/book?organisationId=35&locationId=37", rendered);
        Assert.Contains("id=\"events\"", rendered);
        Assert.Contains("href=\"#events\"", rendered);
    }

    [Fact]
    public void Public_display_helpers_format_units_prices_and_hide_other()
    {
        Assert.Equal("napz", PublicSiteDisplay.PreferDisplayName("APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED", "napz"));
        Assert.Equal("Wonder", PublicSiteDisplay.PreferDisplayName("Wonder", "Main"));
        Assert.Equal("2 km", PublicSiteDisplay.FormatDistance("2"));
        Assert.Equal("5 min", PublicSiteDisplay.FormatTravelTime("5"));
        Assert.Equal("₹3,999", PublicSiteDisplay.FormatInrPrice("3999"));
        Assert.Equal("", PublicSiteDisplay.PublicCategory("other"));
        var (a1, a2) = PublicSiteDisplay.DeduplicateAddress(
            "Cuddalore Main Road, Opp to Aiswariya Home Needs",
            "Cuddalore Main Road, Opp to Aiswariya Home Needs");
        Assert.Equal("Cuddalore Main Road, Opp to Aiswariya Home Needs", a1);
        Assert.Equal("", a2);
    }

    static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        for (var i = 0; (i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0; i += needle.Length)
            count++;
        return count;
    }
}
