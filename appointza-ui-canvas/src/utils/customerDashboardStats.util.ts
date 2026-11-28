import type { BookedAppoinmentRes } from "@/models/appoinment.model";
import type { GuestHospitalityBookingMineItem } from "@/services/guestHospitalityBooking.service";
import { toAppointmentStatusBucket } from "@/utils/appointmentStatus.util";

export type CustomerBookingBucket = "ACTIVE" | "COMPLETED" | "CANCELLED" | "NO_SHOW";

export type CustomerDashboardCounts = {
  total: number;
  active: number;
  completed: number;
  cancelled: number;
  noShow: number;
};

export function todayIstIso(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Kolkata",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(now);
}

export function resolveNormalizedRoomStayState(
  stay: Pick<GuestHospitalityBookingMineItem, "status" | "closed" | "check_out" | "can_cancel">,
  todayIso: string = todayIstIso(),
): {
  bucket: CustomerBookingBucket;
  normalizedStatus: string;
  closed: boolean;
  isPast: boolean;
  canCancel: boolean;
} {
  const raw = (stay.status || "").trim().toLowerCase();
  const checkOutIso = (stay.check_out || "").trim().slice(0, 10);
  const isPast = Boolean(checkOutIso && checkOutIso < todayIso);

  if (raw === "cancelled" || raw === "canceled") {
    return { bucket: "CANCELLED", normalizedStatus: "cancelled", closed: true, isPast, canCancel: false };
  }
  if (raw === "no_show" || raw === "noshow") {
    return { bucket: "NO_SHOW", normalizedStatus: "no_show", closed: true, isPast, canCancel: false };
  }
  if (raw === "checked_out" || raw === "completed") {
    return { bucket: "COMPLETED", normalizedStatus: "checked_out", closed: true, isPast, canCancel: false };
  }
  if (stay.closed) {
    return { bucket: "COMPLETED", normalizedStatus: "checked_out", closed: true, isPast, canCancel: false };
  }
  // Any stay whose check-out date passed without check-in is a no-show (never stays Reserved).
  if (isPast && raw !== "checked_in" && raw !== "occupied") {
    return { bucket: "NO_SHOW", normalizedStatus: "no_show", closed: true, isPast: true, canCancel: false };
  }
  return {
    bucket: "ACTIVE",
    normalizedStatus: raw || "reserved",
    closed: false,
    isPast,
    canCancel: Boolean(stay.can_cancel) && !isPast && raw !== "checked_in",
  };
}

export function resolveAppointmentCustomerBucket(
  appointment: Pick<BookedAppoinmentRes, "statuscode">,
): CustomerBookingBucket {
  switch (toAppointmentStatusBucket(appointment.statuscode)) {
    case "COMPLETED":
      return "COMPLETED";
    case "CANCELLED":
      return "CANCELLED";
    case "NO_SHOW":
      return "NO_SHOW";
    case "CONFIRMED":
    case "PENDING":
    case "IN_PROGRESS":
    default:
      return "ACTIVE";
  }
}

/**
 * Computes customer dashboard bucket counts from the exact same normalized state used by the UI lists.
 * Total strictly equals the sum of Active + Completed + Cancelled + No-show.
 */
export function computeCustomerDashboardCounts(
  appointments: Pick<BookedAppoinmentRes, "statuscode">[],
  roomBookings: Pick<GuestHospitalityBookingMineItem, "status" | "closed" | "check_out" | "can_cancel">[],
  todayIso: string = todayIstIso(),
): CustomerDashboardCounts {
  let active = 0;
  let completed = 0;
  let cancelled = 0;
  let noShow = 0;

  for (const appt of appointments) {
    const bucket = resolveAppointmentCustomerBucket(appt);
    if (bucket === "ACTIVE") active += 1;
    else if (bucket === "COMPLETED") completed += 1;
    else if (bucket === "CANCELLED") cancelled += 1;
    else if (bucket === "NO_SHOW") noShow += 1;
  }

  for (const stay of roomBookings) {
    const { bucket } = resolveNormalizedRoomStayState(stay, todayIso);
    if (bucket === "ACTIVE") active += 1;
    else if (bucket === "COMPLETED") completed += 1;
    else if (bucket === "CANCELLED") cancelled += 1;
    else if (bucket === "NO_SHOW") noShow += 1;
  }

  return {
    total: active + completed + cancelled + noShow,
    active,
    completed,
    cancelled,
    noShow,
  };
}
