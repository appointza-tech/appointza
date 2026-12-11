import type { OrganisationRoom, RoomStayRecord } from "@/models/hospitality.model";
import { statusLabel } from "@/models/hospitality.model";
import { formatRoomStayStatus } from "@/utils/appointzaFormatters";

const INACTIVE_BOOKING_STATUSES = new Set(["available", "maintenance", "blocked"]);

export function roomHasActiveBooking(room: OrganisationRoom): boolean {
  if (room.has_active_booking) return true;
  const hasGuest = Boolean(room.guest?.name?.trim() || room.guest?.phone?.trim());
  const status = (room.status || "").toLowerCase();
  return hasGuest || !INACTIVE_BOOKING_STATUSES.has(status);
}

function collectStays(room: OrganisationRoom | null | undefined): RoomStayRecord[] {
  if (!room) return [];
  const stored = room.booking?.stays;
  if (Array.isArray(stored) && stored.length > 0) {
    return stored.filter((s) => Boolean(s?.check_in?.trim() && s?.check_out?.trim()));
  }
  if (room.booking?.check_in?.trim() && room.booking?.check_out?.trim()) {
    return [
      {
        booking_id: room.booking.booking_id || "",
        booking_guid: "",
        check_in: room.booking.check_in,
        check_out: room.booking.check_out,
        nights: room.booking.nights || 0,
        guest: room.guest,
        payment: room.payment,
        package_ids: [],
        closed: false,
        status: room.status || "reserved",
      } as RoomStayRecord,
    ];
  }
  return [];
}

function phoneMatches(a: string, b: string): boolean {
  const left = (a || "").replace(/\D/g, "");
  const right = (b || "").replace(/\D/g, "");
  if (!left || !right) return false;
  if (left.length >= 10 && right.length >= 10) {
    return left.slice(-10) === right.slice(-10);
  }
  return left === right || left.endsWith(right) || right.endsWith(left);
}

/** Expand room stay history into one display row per matching stay for a customer. */
export function expandClientRoomStays(
  rooms: OrganisationRoom[],
  client: { mobile?: string; room_id?: number },
): OrganisationRoom[] {
  const phone = client.mobile || "";
  const rows: OrganisationRoom[] = [];

  for (const room of rooms) {
    const stays = collectStays(room);
    for (const stay of stays) {
      const stayPhone = stay.guest?.phone || room.guest?.phone || "";
      const matchedByPhone = phoneMatches(phone, stayPhone);
      const matchedByRoom = !phone && Boolean(client.room_id && room.id === client.room_id);
      if (!matchedByRoom && !matchedByPhone) continue;

      rows.push({
        ...room,
        guest: stay.guest ?? room.guest,
        payment: stay.payment ?? room.payment,
        booking: {
          booking_id: stay.booking_id || room.booking?.booking_id || "",
          check_in: stay.check_in,
          check_out: stay.check_out,
          nights: stay.nights || 0,
          stays: room.booking?.stays ?? stays,
        },
        status: stay.closed
          ? stay.status || "checked_out"
          : stay.status || room.status || "reserved",
        has_active_booking: !stay.closed && (stay.status || "") !== "cancelled",
      } as OrganisationRoom);
    }
  }

  return rows.sort((a, b) => {
    const aIn = a.booking?.check_in || "";
    const bIn = b.booking?.check_in || "";
    return bIn.localeCompare(aIn);
  });
}

export function getLatestNonCancelledRoomStay(roomStays: OrganisationRoom[]): OrganisationRoom | null {
  const latestFirst = [...roomStays].sort((a, b) =>
    (b.booking?.check_in || "").localeCompare(a.booking?.check_in || ""),
  );
  return latestFirst.find((stay) => (stay.status || "").trim().toLowerCase() !== "cancelled")
    ?? latestFirst[0]
    ?? null;
}

export function getRoomBookingStartDate(room: OrganisationRoom): Date | null {
  const checkIn = room.booking?.check_in?.trim();
  if (!checkIn) return null;
  // Calendar date only — UTC noon avoids local timezone day shift for yyyy-MM-dd.
  const isoDay = checkIn.slice(0, 10);
  const match = isoDay.match(/^(\d{4})-(\d{2})-(\d{2})$/);
  if (!match) return null;
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]), 12, 0, 0));
  return Number.isNaN(date.getTime()) ? null : date;
}

export function getRoomBookingEndDate(room: OrganisationRoom): Date | null {
  const checkOut = room.booking?.check_out?.trim();
  if (!checkOut) return null;
  const isoDay = checkOut.slice(0, 10);
  const match = isoDay.match(/^(\d{4})-(\d{2})-(\d{2})$/);
  if (!match) return null;
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]), 12, 0, 0));
  return Number.isNaN(date.getTime()) ? null : date;
}

export function roomBookingLabel(room: OrganisationRoom): string {
  const number = room.room_number?.trim() || "—";
  const name = room.room_name?.trim();
  return name ? `Room ${number} — ${name}` : `Room ${number}`;
}

export function roomGuestName(room: OrganisationRoom): string {
  return room.guest?.name?.trim() || "Guest";
}

export function roomGuestPhone(room: OrganisationRoom): string {
  return room.guest?.phone?.trim() || "—";
}

export function roomBookingReference(room: OrganisationRoom): string {
  return room.booking?.booking_id?.trim() || "—";
}

export function roomIsPaid(room: OrganisationRoom): boolean {
  const total = room.payment?.total ?? 0;
  const paid = room.payment?.paid ?? 0;
  if (total <= 0) return paid > 0;
  return paid >= total;
}

export function roomPaymentSummary(room: OrganisationRoom): string {
  const stayStatus = (resolveRoomStay(room)?.status || room.status || "").trim().toLowerCase();
  if (stayStatus === "cancelled" || stayStatus === "no_show") {
    return formatRoomStayStatus(stayStatus);
  }
  const total = room.payment?.total ?? 0;
  const paid = room.payment?.paid ?? 0;
  const balance = room.payment?.balance ?? Math.max(0, total - paid);
  if (total <= 0) return "—";
  if (balance <= 0) return `Paid · ₹${paid.toLocaleString("en-IN")}`;
  return `₹${paid.toLocaleString("en-IN")} paid · ₹${balance.toLocaleString("en-IN")} due`;
}

export function roomStatusDisplay(room: OrganisationRoom): string {
  const active = resolveRoomStay(room);
  const raw = active ? (active.status || room.status) : room.status;
  return formatRoomStayStatus(raw, active?.closed);
}

export function isOccupyingStayRecord(stay: RoomStayRecord | null | undefined): boolean {
  if (!stay || stay.closed) return false;
  const status = (stay.status || "").trim().toLowerCase();
  return status !== "cancelled" && status !== "no_show" && status !== "checked_out";
}

export function getActiveStayOnDate(
  room: OrganisationRoom | null | undefined,
  dayIso: string,
): RoomStayRecord | null {
  const stays = collectStays(room).filter((s) => !s.closed && !["cancelled", "no_show", "checked_out"].includes((s.status || "").trim().toLowerCase()));
  return (
    stays.find((s) => {
      const start = (s.check_in || "").slice(0, 10);
      const end = (s.check_out || "").slice(0, 10);
      if (!start || !end) return false;
      return dayIso >= start && dayIso < end;
    }) ?? null
  );
}

export function getNextUpcomingStay(
  room: OrganisationRoom | null | undefined,
  dayIso: string,
): RoomStayRecord | null {
  const upcoming = collectStays(room)
    .filter((s) => !s.closed && !["cancelled", "no_show", "checked_out"].includes((s.status || "").trim().toLowerCase()))
    .filter((s) => (s.check_in || "").slice(0, 10) > dayIso)
    .sort((a, b) => (a.check_in || "").localeCompare(b.check_in || ""));
  return upcoming[0] ?? null;
}

export function resolveRoomStay(room: OrganisationRoom | null | undefined): RoomStayRecord | null {
  if (!room) return null;
  const stays = collectStays(room);
  if (stays.length === 0) return null;
  const bookingId = (room.booking?.booking_id || "").trim().toLowerCase();
  if (bookingId) {
    const exact = stays.find((s) => (s.booking_id || "").trim().toLowerCase() === bookingId);
    if (exact) return exact;
  }
  return stays.find((s) => !s.closed) ?? stays[stays.length - 1] ?? null;
}

/** Strict current/upcoming stay for room master preview — never returns cancelled, no-show, or checked-out stays. */
export function resolveActiveCurrentOrUpcomingStay(
  room: OrganisationRoom | null | undefined,
): RoomStayRecord | null {
  if (!room) return null;
  const occupying = collectStays(room)
    .filter((s) => isOccupyingStayRecord(s))
    .sort((a, b) => (a.check_in || "").localeCompare(b.check_in || ""));
  if (occupying.length === 0) return null;

  const bookingId = (room.booking?.booking_id || "").trim().toLowerCase();
  if (bookingId) {
    const exact = occupying.find((s) => (s.booking_id || "").trim().toLowerCase() === bookingId);
    if (exact) return exact;
  }
  return occupying[0] ?? null;
}

export type RoomValidationResult = {
  isValid: boolean;
  errors: {
    room_number?: string;
    capacity?: string;
    price_per_night?: string;
    weekend_price?: string;
  };
};

export function validateOrganisationRoomDraft(
  draft: OrganisationRoom,
  existingRooms: OrganisationRoom[] = [],
): RoomValidationResult {
  const errors: RoomValidationResult["errors"] = {};
  const roomNumber = (draft.room_number || "").trim();
  if (!roomNumber) {
    errors.room_number = "Room number is required.";
  } else {
    const dup = existingRooms.some(
      (r) =>
        r.id !== draft.id &&
        (draft.organisation_location_id <= 0 ||
          r.organisation_location_id === draft.organisation_location_id) &&
        (r.room_number || "").trim().toLowerCase() === roomNumber.toLowerCase(),
    );
    if (dup) {
      errors.room_number = `Room ${roomNumber} already exists at this location.`;
    }
  }

  const adults = Number(draft.capacity?.adults_allowed ?? 0);
  const totalGuests = Number(draft.capacity?.total_guests ?? 0);
  if (adults < 1 || totalGuests < 1) {
    errors.capacity = "Room must allow at least 1 adult and 1 total guest.";
  }

  const weekdayPrice = Number(draft.pricing?.price_per_night ?? 0);
  if (!Number.isFinite(weekdayPrice) || weekdayPrice < 1) {
    errors.price_per_night = "Weekday price must be at least ₹1.";
  }

  const weekendPrice = Number(draft.pricing?.weekend_price ?? 0);
  if (!Number.isFinite(weekendPrice) || weekendPrice < 0 || (weekendPrice > 0 && weekendPrice < 1)) {
    errors.weekend_price = "Weekend price must be ₹0 (use weekday rate) or at least ₹1.";
  }

  return { isValid: Object.keys(errors).length === 0, errors };
}

export function resolveRoomBookingId(room: OrganisationRoom | null | undefined): string {
  if (!room) return "";
  return room.booking?.booking_id?.trim() || resolveRoomStay(room)?.booking_id?.trim() || "";
}

export function canCheckInStay(
  stay: Pick<RoomStayRecord, "check_in" | "check_out" | "closed" | "status"> | null | undefined,
  todayIso: string,
): boolean {
  if (!stay || stay.closed) return false;
  const status = (stay.status || "").trim().toLowerCase();
  if (status === "checked_in" || status === "checked_out" || status === "cancelled" || status === "no_show") {
    return false;
  }
  if (stay.check_in && todayIso < stay.check_in.slice(0, 10)) return false;
  if (stay.check_out && todayIso > stay.check_out.slice(0, 10)) return false;
  return true;
}

export function canCancelStay(
  stay: Pick<RoomStayRecord, "closed" | "status"> | null | undefined,
): boolean {
  if (!stay) return false;
  const status = (stay.status || "").trim().toLowerCase();
  if (stay.closed || status === "checked_out" || status === "cancelled" || status === "no_show") {
    return false;
  }
  return true;
}

export function formatRoomPricingRateSummary(
  pricing?: { price_per_night?: number; weekend_price?: number } | null,
): string {
  const weekday = Number(pricing?.price_per_night ?? 0);
  const weekend = Number(pricing?.weekend_price ?? 0);
  const fmt = (v: number) => `₹${v.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
  if (weekday > 0 && weekend > 0 && weekend !== weekday) {
    return `${fmt(weekday)}/night · ${fmt(weekend)}/night (Fri–Sun)`;
  }
  if (weekday > 0) return `${fmt(weekday)}/night`;
  if (weekend > 0) return `${fmt(weekend)}/night (Fri–Sun)`;
  return "";
}

export function roomMatchesSearch(room: OrganisationRoom, searchTerm: string): boolean {
  const q = searchTerm.trim().toLowerCase();
  if (!q) return true;
  const haystack = [
    roomGuestName(room),
    roomGuestPhone(room),
    room.guest?.email,
    room.room_number,
    room.room_name,
    room.booking?.booking_id,
    room.status,
    roomStatusDisplay(room),
  ]
    .filter(Boolean)
    .join(" ")
    .toLowerCase();
  return haystack.includes(q);
}
