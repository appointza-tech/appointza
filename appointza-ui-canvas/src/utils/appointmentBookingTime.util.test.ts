import { describe, expect, it } from "vitest";
import { isTimeSlotInPastForTodayIst } from "./appointmentBookingTime.util";

describe("isTimeSlotInPastForTodayIst", () => {
  it("marks earlier slots today in IST as past", () => {
    // 2026-12-29 21:42 IST = 2026-12-29T16:12:00Z
    const now = new Date("2026-12-29T16:12:00Z");
    const today = new Date(2026, 11, 29);
    expect(isTimeSlotInPastForTodayIst(today, "09:00:00", now)).toBe(true);
    expect(isTimeSlotInPastForTodayIst(today, "16:00:00", now)).toBe(true);
    expect(isTimeSlotInPastForTodayIst(today, "22:00:00", now)).toBe(false);
  });

  it("does not mark future dates as past", () => {
    const now = new Date("2026-12-29T16:12:00Z");
    const tomorrow = new Date(2026, 11, 30);
    expect(isTimeSlotInPastForTodayIst(tomorrow, "09:00:00", now)).toBe(false);
  });

  it("marks all slots on past dates as past", () => {
    const now = new Date("2026-12-29T16:12:00Z");
    const yesterday = new Date(2026, 11, 28);
    expect(isTimeSlotInPastForTodayIst(yesterday, "09:00:00", now)).toBe(true);
    expect(isTimeSlotInPastForTodayIst(yesterday, "23:30:00", now)).toBe(true);
  });
});
