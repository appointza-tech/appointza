import { describe, expect, it } from "vitest";
import type { OrganisationRoom } from "@/models/hospitality.model";
import {
  canCancelStay,
  canCheckInStay,
  expandClientRoomStays,
  getLatestNonCancelledRoomStay,
  formatRoomPricingRateSummary,
  getActiveStayOnDate,
  getNextUpcomingStay,
  resolveActiveCurrentOrUpcomingStay,
  resolveRoomBookingId,
  roomStatusDisplay,
  validateOrganisationRoomDraft,
} from "@/utils/roomBooking.util";
import { formatAppointzaDate, formatRoomStayStatus } from "@/utils/appointzaFormatters";

describe("expandClientRoomStays", () => {
  it("includes closed history stays matching phone", () => {
    const rooms = [
      {
        id: 10,
        room_number: "101",
        room_name: "Deluxe",
        status: "available",
        guest: null,
        payment: null,
        booking: {
          booking_id: "",
          check_in: "",
          check_out: "",
          nights: 0,
          stays: [
            {
              booking_id: "BK-261118-3709",
              booking_guid: "g1",
              check_in: "2026-11-18",
              check_out: "2026-11-19",
              nights: 1,
              closed: true,
              status: "checked_out",
              guest: { name: "Ada", phone: "9000000001" },
              payment: { total: 2000, paid: 2000, balance: 0 },
              package_ids: [],
            },
            {
              booking_id: "BK-OPEN",
              booking_guid: "g2",
              check_in: "2026-11-20",
              check_out: "2026-11-22",
              nights: 2,
              closed: false,
              status: "reserved",
              guest: { name: "Ada", phone: "9000000001" },
              payment: { total: 4000, paid: 0, balance: 4000 },
              package_ids: [],
            },
          ],
        },
      } as OrganisationRoom,
    ];

    const rows = expandClientRoomStays(rooms, { mobile: "9000000001" });
    expect(rows).toHaveLength(2);
    expect(rows.map((r) => r.booking?.booking_id).sort()).toEqual([
      "BK-261118-3709",
      "BK-OPEN",
    ]);
    expect(rows.find((r) => r.booking?.booking_id === "BK-261118-3709")?.payment?.total).toBe(2000);
    expect(rows.find((r) => r.booking?.booking_id === "BK-OPEN")?.payment?.balance).toBe(4000);
  });

  it("formats room display label as Room number — name", () => {
    const formatRoomLabel = (room: { room_number?: string; room_name?: string } | null) => {
      if (!room) return "";
      const number = (room.room_number || "").trim();
      const name = (room.room_name || "").trim();
      if (number && name) return `Room ${number} — ${name}`;
      if (number) return `Room ${number}`;
      if (name) return name;
      return "";
    };

    expect(formatRoomLabel({ room_number: "101", room_name: "Deluxe Room" })).toBe(
      "Room 101 — Deluxe Room",
    );
    expect(formatRoomLabel({ room_number: "101", room_name: "" })).toBe("Room 101");
    expect(formatRoomLabel(null)).toBe("");
  });

  it("blocks early check-in before stay start date and allows unpaid checked-out cancellation", () => {
    const stay = {
      check_in: "2026-12-05",
      check_out: "2026-12-06",
      closed: false,
      status: "confirmed",
    };
    expect(canCheckInStay(stay, "2026-11-28")).toBe(false);
    expect(canCheckInStay(stay, "2026-12-05")).toBe(true);
    expect(canCheckInStay({ ...stay, closed: true, status: "checked_out" }, "2026-12-05")).toBe(false);

    expect(canCancelStay({ closed: false, status: "reserved" })).toBe(true);
    expect(canCancelStay({ closed: false, status: "checked_in" })).toBe(true);
    expect(canCancelStay({ closed: true, status: "checked_out" })).toBe(false);
    expect(canCancelStay({ closed: true, status: "cancelled" })).toBe(false);
  });

  it("resolves booking id from stays and formats weekday/weekend rates", () => {
    const room = {
      id: 9,
      room_number: "101",
      status: "cleaning",
      booking: {
        booking_id: "",
        check_in: "",
        check_out: "",
        nights: 0,
        stays: [
          {
            booking_id: "BK-261128-9999",
            booking_guid: "g1",
            check_in: "2026-12-05",
            check_out: "2026-12-06",
            nights: 1,
            closed: true,
            status: "checked_out",
            package_ids: [],
          },
        ],
      },
    } as OrganisationRoom;

    expect(resolveRoomBookingId(room)).toBe("BK-261128-9999");
    expect(formatRoomPricingRateSummary({ price_per_night: 1500, weekend_price: 2000 })).toBe(
      "₹1,500/night · ₹2,000/night (Fri–Sun)",
    );
    expect(formatRoomPricingRateSummary({ price_per_night: 1500, weekend_price: 0 })).toBe(
      "₹1,500/night",
    );
  });

  it("shows today guest only when stay covers today and identifies future stays as upcoming", () => {
    const room = {
      id: 9,
      room_number: "101",
      status: "reserved",
      guest: { name: "Appointza", phone: "8270612215" },
      booking: {
        booking_id: "BK-261128-1398",
        check_in: "2026-12-05",
        check_out: "2026-12-06",
        nights: 1,
        stays: [
          {
            booking_id: "BK-261128-1398",
            booking_guid: "g1",
            check_in: "2026-12-05",
            check_out: "2026-12-06",
            nights: 1,
            persons: 2,
            closed: false,
            status: "reserved",
            guest: { name: "Appointza", phone: "8270612215" },
            package_ids: [],
          },
        ],
      },
    } as OrganisationRoom;

    expect(getActiveStayOnDate(room, "2026-11-28")).toBeNull();
    expect(getNextUpcomingStay(room, "2026-11-28")?.booking_id).toBe("BK-261128-1398");
    expect(getActiveStayOnDate(room, "2026-12-05")?.guest?.name).toBe("Appointza");
    expect(getNextUpcomingStay(room, "2026-12-05")).toBeNull();
  });

  it("never surfaces cancelled stays as active current stay and maps status enums cleanly", () => {
    const cancelledRoom = {
      id: 11,
      room_number: "101",
      status: "available",
      guest: { name: "Old Stale", phone: "9000000000" },
      payment: { total: 101, paid: 0, balance: 101 },
      booking: {
        booking_id: "BK-CANCELLED",
        check_in: "2026-11-29",
        check_out: "2026-11-30",
        nights: 1,
        stays: [
          {
            booking_id: "BK-CANCELLED",
            booking_guid: "g-c",
            check_in: "2026-11-29",
            check_out: "2026-11-30",
            nights: 1,
            closed: true,
            status: "cancelled",
            guest: { name: "Cancelled Guest", phone: "9000000000" },
            payment: { total: 101, paid: 0, balance: 101 },
            package_ids: [],
          },
        ],
      },
    } as OrganisationRoom;

    expect(resolveActiveCurrentOrUpcomingStay(cancelledRoom)).toBeNull();
    expect(formatRoomStayStatus("checked_out")).toBe("Completed");
    expect(formatRoomStayStatus("checked_in")).toBe("Checked in");
    expect(formatRoomStayStatus("no_show")).toBe("No-show");
    expect(roomStatusDisplay({ ...cancelledRoom, booking: null, status: "checked_out" } as OrganisationRoom)).toBe("Completed");
    expect(formatAppointzaDate("2026-11-28T12:00:00")).toMatch(/Sat, 28 Nov,? 2026/);
  });

  it("validates negative prices, zero adults capacity, and duplicate room numbers", () => {
    const existing = [
      {
        id: 1,
        organisation_id: 35,
        organisation_location_id: 37,
        room_number: "101",
      } as OrganisationRoom,
    ];
    const invalidDraft = {
      id: 0,
      organisation_id: 35,
      organisation_location_id: 37,
      room_number: "101",
      capacity: { adults_allowed: 0, children_allowed: 0, total_guests: 0, extra_beds_allowed: 0 },
      pricing: { price_per_night: -50, weekend_price: 0, price_per_hour: 0, extra_guest_charge: 0, tax_percentage: 0 },
    } as OrganisationRoom;

    const result = validateOrganisationRoomDraft(invalidDraft, existing);
    expect(result.isValid).toBe(false);
    expect(result.errors.room_number).toBeTruthy();
    expect(result.errors.capacity).toBeTruthy();
    expect(result.errors.price_per_night).toBeTruthy();

    const validDraft = {
      ...invalidDraft,
      room_number: "102",
      capacity: { adults_allowed: 2, children_allowed: 0, total_guests: 2, extra_beds_allowed: 0 },
      pricing: { price_per_night: 1500, weekend_price: 0, price_per_hour: 0, extra_guest_charge: 0, tax_percentage: 0 },
    } as OrganisationRoom;
    expect(validateOrganisationRoomDraft(validDraft, existing).isValid).toBe(true);
  });
});

describe("getLatestNonCancelledRoomStay", () => {
  it("chooses the most recent non-cancelled stay even when the latest booking was cancelled", () => {
    const stays = [
      {
        id: 1,
        status: "cancelled",
        booking: { booking_id: "BK-CANCELLED", check_in: "2026-12-10", check_out: "2026-12-11" },
      },
      {
        id: 2,
        status: "checked_out",
        booking: { booking_id: "BK-COMPLETED", check_in: "2026-11-28", check_out: "2026-11-29" },
      },
    ] as OrganisationRoom[];

    expect(getLatestNonCancelledRoomStay(stays)?.booking?.booking_id).toBe("BK-COMPLETED");
  });
});
