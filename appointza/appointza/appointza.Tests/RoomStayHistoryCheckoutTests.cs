using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using Xunit;

namespace appointza.Tests;

public class RoomStayHistoryCheckoutTests
{
    [Fact]
    public void RoomIdentifierMatches_accepts_numeric_id_room_code_and_room_number()
    {
        var room = new OrganisationRoom
        {
            id = 9,
            room_number = "101",
            booking_rules = new RoomBookingRulesData { room_code = "room-101" },
        };

        Assert.True(GuestHospitalityBookingService.RoomIdentifierMatches(room, "9"));
        Assert.True(GuestHospitalityBookingService.RoomIdentifierMatches(room, "room-101"));
        Assert.True(GuestHospitalityBookingService.RoomIdentifierMatches(room, "101"));
        Assert.False(GuestHospitalityBookingService.RoomIdentifierMatches(room, "10"));
    }

    [Fact]
    public void CompleteCheckout_closes_stay_and_board_shows_available()
    {
        var room = new OrganisationRoom
        {
            status = "occupied",
            guest = new RoomGuestData { name = "Ada", phone = "9000000001" },
            booking = new RoomBookingData
            {
                booking_id = "BK-1",
                check_in = "2026-11-18",
                check_out = "2026-11-20",
                nights = 2,
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-1",
                        check_in = "2026-11-18",
                        check_out = "2026-11-20",
                        nights = 2,
                        closed = false,
                        guest = new RoomGuestData { name = "Ada", phone = "9000000001" },
                    },
                ],
            },
        };

        var asOf = new DateOnly(2026, 11, 19);
        RoomStayHistory.CompleteCheckout(room, asOf);

        Assert.Equal("available", room.status);
        Assert.False(RoomStayHistory.HasActiveBooking(room));
        Assert.Equal("Available", RoomStayHistory.GetAvailabilityState(room, asOf));
        var completedStay = Assert.Single(RoomStayHistory.Collect(room));
        Assert.True(completedStay.closed);
        Assert.False(string.IsNullOrWhiteSpace(completedStay.checked_out_at));
        Assert.Equal("System", completedStay.checked_out_by);
    }

    [Fact]
    public void Collect_and_overlay_preserve_stay_audit_timestamps_and_actors()
    {
        var room = new OrganisationRoom
        {
            status = "cleaning",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-AUDIT",
                        check_in = "2026-11-18",
                        check_out = "2026-11-19",
                        status = "checked_out",
                        closed = true,
                        checked_in_at = "2026-11-18T08:30:00Z",
                        checked_in_by = "Owner",
                        checked_out_at = "2026-11-19T17:53:00Z",
                        checked_out_by = "Manager",
                    },
                ],
            },
        };

        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 11, 19));
        var stay = Assert.Single(RoomStayHistory.Collect(room));

        Assert.Equal("2026-11-18T08:30:00Z", stay.checked_in_at);
        Assert.Equal("Owner", stay.checked_in_by);
        Assert.Equal("2026-11-19T17:53:00Z", stay.checked_out_at);
        Assert.Equal("Manager", stay.checked_out_by);
    }

    [Fact]
    public void OverlayBoardDay_selects_the_latest_completed_stay_not_the_first_history_row()
    {
        var room = new OrganisationRoom
        {
            status = "cleaning",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-OLD",
                        check_in = "2026-11-28",
                        check_out = "2026-11-29",
                        status = "checked_out",
                        closed = true,
                        checked_out_at = "2026-11-29T05:00:00Z",
                    },
                    new RoomStayRecord
                    {
                        booking_id = "BK-NEW",
                        check_in = "2026-11-28",
                        check_out = "2026-11-29",
                        status = "checked_out",
                        closed = true,
                        checked_out_at = "2026-11-29T06:00:00Z",
                    },
                ],
            },
        };

        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 11, 29));

        Assert.Equal("BK-NEW", room.booking.booking_id);
    }

    [Fact]
    public void GetAvailabilityState_ignores_closed_stays()
    {
        var room = new OrganisationRoom
        {
            status = "available",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-2",
                        check_in = "2026-11-18",
                        check_out = "2026-11-20",
                        closed = true,
                    },
                ],
            },
        };

        Assert.Equal(
            "Available",
            RoomStayHistory.GetAvailabilityState(room, new DateOnly(2026, 11, 19)));
    }

    [Fact]
    public void OverlayBoardDay_clears_guest_when_no_stay_on_date()
    {
        var room = new OrganisationRoom
        {
            status = "reserved",
            guest = new RoomGuestData { name = "Ada", phone = "9000000001" },
            booking = new RoomBookingData
            {
                booking_id = "BK-3",
                check_in = "2026-11-18",
                check_out = "2026-11-20",
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-3",
                        check_in = "2026-11-18",
                        check_out = "2026-11-20",
                        closed = false,
                        guest = new RoomGuestData { name = "Ada", phone = "9000000001" },
                    },
                ],
            },
        };

        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 11, 21));
        Assert.Null(room.guest);
        Assert.True(string.IsNullOrEmpty(room.booking?.booking_id));
    }

    [Fact]
    public void OverlayBoardDay_shows_departing_guest_on_checkout_day()
    {
        var room = new OrganisationRoom
        {
            status = "occupied",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-4",
                        check_in = "2026-11-18",
                        check_out = "2026-11-20",
                        closed = false,
                        guest = new RoomGuestData { name = "Bob" },
                    },
                ],
            },
        };

        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 11, 20));
        Assert.Equal("Bob", room.guest?.name);
        Assert.Equal("Check-out", RoomStayHistory.GetAvailabilityState(room, new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public void OverlapsAnyStayWindow_allows_non_overlapping_hourly_same_day()
    {
        var room = new OrganisationRoom
        {
            status = "reserved",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-H1",
                        check_in = "2026-11-18",
                        check_out = "2026-11-18",
                        check_in_time = "10:00",
                        check_out_time = "12:00",
                        closed = false,
                        status = "reserved",
                    },
                ],
            },
        };

        var morning = new DateTime(2026, 11, 18, 10, 0, 0);
        var noon = new DateTime(2026, 11, 18, 12, 0, 0);
        var afternoonStart = new DateTime(2026, 11, 18, 14, 0, 0);
        var afternoonEnd = new DateTime(2026, 11, 18, 16, 0, 0);
        var overlapStart = new DateTime(2026, 11, 18, 11, 0, 0);
        var overlapEnd = new DateTime(2026, 11, 18, 13, 0, 0);

        Assert.False(RoomStayHistory.OverlapsAnyStayWindow(room, afternoonStart, afternoonEnd));
        Assert.True(RoomStayHistory.OverlapsAnyStayWindow(room, morning, noon));
        Assert.True(RoomStayHistory.OverlapsAnyStayWindow(room, overlapStart, overlapEnd));
        Assert.False(RoomStayHistory.TimestampRangesOverlap(morning, noon, afternoonStart, afternoonEnd));
        Assert.True(RoomStayHistory.TimestampRangesOverlap(morning, noon, overlapStart, overlapEnd));
    }

    [Fact]
    public void OverlapsAnyStayWindow_overnight_still_blocks_nights()
    {
        var room = new OrganisationRoom
        {
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-O1",
                        check_in = "2026-11-18",
                        check_out = "2026-11-20",
                        check_in_time = "14:00",
                        check_out_time = "11:00",
                        closed = false,
                        status = "confirmed",
                    },
                ],
            },
        };

        Assert.True(RoomStayHistory.OverlapsAnyStayWindow(
            room,
            new DateTime(2026, 11, 19, 14, 0, 0),
            new DateTime(2026, 11, 20, 11, 0, 0)));
        Assert.False(RoomStayHistory.OverlapsAnyStayWindow(
            room,
            new DateTime(2026, 11, 20, 14, 0, 0),
            new DateTime(2026, 11, 21, 11, 0, 0)));
    }

    [Fact]
    public void ValidateCheckInWindow_rejects_early_checkin_and_allows_stay_date()
    {
        var stay = new RoomStayRecord
        {
            booking_id = "BK-DEC5",
            check_in = "2026-12-05",
            check_out = "2026-12-06",
            status = "reserved",
        };

        var earlyEx = Assert.Throws<InvalidOperationException>(() =>
            OrganisationRoomService.ValidateCheckInWindow(stay, new DateOnly(2026, 11, 28)));
        Assert.Contains("2026-12-05", earlyEx.Message);

        var lateEx = Assert.Throws<InvalidOperationException>(() =>
            OrganisationRoomService.ValidateCheckInWindow(stay, new DateOnly(2026, 12, 7)));
        Assert.Contains("2026-12-06", lateEx.Message);

        OrganisationRoomService.ValidateCheckInWindow(stay, new DateOnly(2026, 12, 5));
        OrganisationRoomService.ValidateCheckInWindow(stay, new DateOnly(2026, 12, 6));
    }

    [Fact]
    public void PreserveStaysOnUpdate_does_not_restore_cleared_guest_when_stays_present()
    {
        var existing = new OrganisationRoom
        {
            status = "occupied",
            guest = new RoomGuestData { name = "Appointza", phone = "8270612215" },
            payment = new RoomPaymentData { total = 2000, paid = 0, balance = 2000 },
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-1",
                        check_in = "2026-12-05",
                        check_out = "2026-12-06",
                        status = "checked_in",
                    },
                ],
            },
        };

        var incoming = new OrganisationRoom
        {
            status = "cleaning",
            guest = null,
            payment = null,
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-1",
                        check_in = "2026-12-05",
                        check_out = "2026-12-06",
                        status = "checked_out",
                        closed = true,
                        payment = new RoomPaymentData { total = 2000, paid = 0, balance = 2000 },
                    },
                ],
            },
        };

        RoomStayHistory.PreserveStaysOnUpdate(incoming, existing);
        Assert.Null(incoming.guest);
        Assert.Null(incoming.payment);
    }

    [Fact]
    public void OverlayBoardDay_and_OccupancyByDay_keep_checked_out_stay_visible_on_stay_dates()
    {
        var room = new OrganisationRoom
        {
            status = "cleaning",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-CO-1",
                        check_in = "2026-12-05",
                        check_out = "2026-12-06",
                        nights = 1,
                        closed = true,
                        status = "checked_out",
                        guest = new RoomGuestData { name = "Appointza", phone = "8270612215" },
                        payment = new RoomPaymentData { total = 2000, paid = 0, balance = 2000 },
                    },
                ],
            },
        };

        var occupancy = RoomStayHistory.OccupancyByDay([room], new DateOnly(2026, 12, 1));
        Assert.True(occupancy.ContainsKey("2026-12-05"));
        Assert.True(occupancy.ContainsKey("2026-12-06"));

        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 12, 5));
        Assert.Equal("BK-CO-1", room.booking?.booking_id);
        Assert.Equal(2000, room.payment?.balance);

        // Unrelated date clears sticky guest/payment cleanly
        RoomStayHistory.OverlayBoardDay(room, new DateOnly(2026, 12, 8));
        Assert.Null(room.guest);
        Assert.Equal("", room.booking?.booking_id);
    }

    [Fact]
    public void Calculator_returns_weekday_and_weekend_night_breakdown()
    {
        var room = new OrganisationRoom
        {
            capacity = new RoomCapacityData { total_guests = 2, extra_beds_allowed = 0 },
            pricing = new RoomPricingData { price_per_night = 1500, weekend_price = 2000 },
        };

        // Thu Dec 3 (weekday 1500) + Fri Dec 4 (weekend 2000) -> Sat Dec 5 checkout
        var quote = HospitalityBookingCalculator.Compute(
            new DateOnly(2026, 12, 3),
            new DateOnly(2026, 12, 5),
            persons: 2,
            extraBeds: 0,
            room: room,
            packages: [],
            packageIds: null,
            guestServices: [],
            guestServiceIds: null);

        Assert.Equal(2, quote.nights);
        Assert.Equal(1, quote.weekday_nights);
        Assert.Equal(1, quote.weekend_nights);
        Assert.Equal(1500, quote.weekday_rate);
        Assert.Equal(2000, quote.weekend_rate);
        Assert.Equal(1500, quote.weekday_room_total);
        Assert.Equal(2000, quote.weekend_room_total);
        Assert.Equal(3500, quote.room_total);

        // Thu–Sun (3 nights: Thu 1500 + Fri 2000 + Sat 2000 = 5500)
        var thuSunQuote = HospitalityBookingCalculator.Compute(
            new DateOnly(2026, 12, 3),
            new DateOnly(2026, 12, 6),
            persons: 2,
            extraBeds: 0,
            room: room);
        Assert.Equal(3, thuSunQuote.nights);
        Assert.Equal(5500, thuSunQuote.room_total);

        // Blank weekend rate falls back to weekday rate across all nights
        var flatRoom = new OrganisationRoom
        {
            capacity = new RoomCapacityData { total_guests = 2 },
            pricing = new RoomPricingData { price_per_night = 1500, weekend_price = 0 },
        };
        var flatQuote = HospitalityBookingCalculator.Compute(
            new DateOnly(2026, 12, 3),
            new DateOnly(2026, 12, 6),
            persons: 2,
            extraBeds: 0,
            room: flatRoom);
        Assert.Equal(4500, flatQuote.room_total);
    }

    [Fact]
    public void OverlapsOtherStays_blocks_overlap_and_allows_back_to_back()
    {
        var dec5Stay = new RoomStayRecord
        {
            booking_id = "BK-5",
            booking_guid = "g-5",
            check_in = "2026-12-05",
            check_out = "2026-12-06",
            status = "reserved",
        };
        var editedStay = new RoomStayRecord
        {
            booking_id = "BK-6",
            booking_guid = "g-6",
            check_in = "2026-12-08",
            check_out = "2026-12-09",
            status = "reserved",
        };
        var stays = new List<RoomStayRecord> { dec5Stay, editedStay };

        // Overlap Dec 5-7 with existing Dec 5-6 -> blocked
        Assert.True(RoomStayHistory.OverlapsOtherStays(
            stays, editedStay, new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 7)));

        // Back-to-back Dec 6-7 after Dec 5-6 -> allowed
        Assert.False(RoomStayHistory.OverlapsOtherStays(
            stays, editedStay, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7)));
    }

    [Fact]
    public void Compute_labels_weekend_night_with_fallback_when_weekend_price_is_blank()
    {
        var flatRoom = new OrganisationRoom
        {
            capacity = new RoomCapacityData { total_guests = 2 },
            pricing = new RoomPricingData { price_per_night = 101, weekend_price = 0 },
        };

        // Sat 28 Nov 2026 -> Sun 29 Nov 2026 (1 weekend night falling back to weekday rate)
        var quote = HospitalityBookingCalculator.Compute(
            new DateOnly(2026, 11, 28),
            new DateOnly(2026, 11, 29),
            persons: 1,
            extraBeds: 0,
            room: flatRoom);

        Assert.Equal(1, quote.nights);
        Assert.Equal(0, quote.weekday_nights);
        Assert.Equal(1, quote.weekend_nights);
        Assert.Equal(101, quote.weekend_rate);
        Assert.True(quote.weekend_rate_fallback);
        Assert.Equal(101, quote.weekend_room_total);
        Assert.Equal(101, quote.room_total);
    }

    [Fact]
    public void OverlayBoardDay_prefers_latest_checkout_stay_over_older_stay_and_preserves_audit_fields()
    {
        var day = new DateOnly(2026, 11, 28);
        var room = new OrganisationRoom
        {
            id = 9,
            room_number = "101",
            status = "cleaning",
            booking = new RoomBookingData
            {
                stays =
                [
                    new RoomStayRecord
                    {
                        booking_id = "BK-261128-2901",
                        booking_guid = "g-old",
                        check_in = "2026-11-28",
                        check_out = "2026-11-29",
                        nights = 1,
                        status = "checked_out",
                        closed = true,
                        checked_out_at = "2026-11-28T10:00:00Z",
                        checked_out_by = "Admin",
                        guest = new RoomGuestData { name = "Older Guest", phone = "9000000001" },
                    },
                    new RoomStayRecord
                    {
                        booking_id = "BK-261128-8543",
                        booking_guid = "g-new",
                        check_in = "2026-11-28",
                        check_out = "2026-11-29",
                        nights = 1,
                        status = "checked_out",
                        closed = true,
                        checked_in_at = "2026-11-28T11:30:00Z",
                        checked_in_by = "Owner",
                        checked_out_at = "2026-11-28T17:53:00Z",
                        checked_out_by = "Owner",
                        guest = new RoomGuestData { name = "Latest Guest", phone = "9000000002" },
                    },
                ],
            },
        };

        RoomStayHistory.OverlayBoardDay(room, day);
        Assert.Equal("BK-261128-8543", room.booking.booking_id);
        Assert.Equal("Latest Guest", room.guest?.name);

        var collected = RoomStayHistory.Collect(room);
        Assert.Equal("2026-11-28T17:53:00Z", collected[1].checked_out_at);
        Assert.Equal("Owner", collected[1].checked_out_by);
    }
}
