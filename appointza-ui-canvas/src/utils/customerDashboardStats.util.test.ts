import { describe, expect, it } from "vitest";
import type { BookedAppoinmentRes } from "@/models/appoinment.model";
import type { GuestHospitalityBookingMineItem } from "@/services/guestHospitalityBooking.service";
import {
  computeCustomerDashboardCounts,
  resolveNormalizedRoomStayState,
} from "@/utils/customerDashboardStats.util";

describe("customerDashboardStats.util", () => {
  it("normalizes past un-checked-in stays (Sep 29-30) to no_show with canCancel false (UC10)", () => {
    const pastReserved = {
      booking_id: "BK-260929-4352",
      check_in: "2026-09-29",
      check_out: "2026-09-30",
      status: "reserved",
      closed: false,
      can_cancel: false,
    } as GuestHospitalityBookingMineItem;

    const normalized = resolveNormalizedRoomStayState(pastReserved, "2026-11-28");
    expect(normalized.normalizedStatus).toBe("no_show");
    expect(normalized.bucket).toBe("NO_SHOW");
    expect(normalized.closed).toBe(true);
    expect(normalized.isPast).toBe(true);
    expect(normalized.canCancel).toBe(false);
  });

  it("matches dashboard bucket counts strictly to lists (UC9: 2 completed, 1 active, 4 cancelled, 4 no-show = 11 total)", () => {
    const appointments = [
      { id: 1, statuscode: "COMPLETED" },
      { id: 2, statuscode: "CONFIRMED" },
      { id: 3, statuscode: "CANCELLED" },
      { id: 4, statuscode: "CANCELLED" },
      { id: 5, statuscode: "NO_SHOW" },
    ] as BookedAppoinmentRes[];

    const roomStays = [
      { booking_id: "B1", status: "checked_out", closed: true, check_out: "2026-11-10" },
      { booking_id: "B2", status: "cancelled", closed: true, check_out: "2026-11-12" },
      { booking_id: "B3", status: "cancelled", closed: true, check_out: "2026-11-14" },
      { booking_id: "B4", status: "no_show", closed: true, check_out: "2026-11-01" },
      { booking_id: "B5", status: "reserved", closed: false, check_out: "2026-09-30" },
      { booking_id: "B6", status: "reserved", closed: false, check_out: "2026-09-20" },
    ] as GuestHospitalityBookingMineItem[];

    const counts = computeCustomerDashboardCounts(appointments, roomStays, "2026-11-28");
    expect(counts.completed).toBe(2);
    expect(counts.active).toBe(1);
    expect(counts.cancelled).toBe(4);
    expect(counts.noShow).toBe(4);
    expect(counts.total).toBe(11);
  });
});
