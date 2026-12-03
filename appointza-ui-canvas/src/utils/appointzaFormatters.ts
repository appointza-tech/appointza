/** Shared IST-facing date/time/money formatters for Appointza UI. */

const IST = "Asia/Kolkata";

export function parseAppointzaDateTime(value: Date | string | number | null | undefined): Date | null {
  if (value == null || value === "") return null;
  const normalized =
    typeof value === "string" &&
    /^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}/.test(value.trim()) &&
    !/([Zz]|[+-]\d{2}:?\d{2})$/.test(value.trim())
      ? `${value.trim().replace(" ", "T")}Z`
      : value;
  const date = value instanceof Date ? value : new Date(normalized);
  return Number.isNaN(date.getTime()) ? null : date;
}

export function todayAppointzaIso(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: IST,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(now);
}

/** e.g. "Thu, 19 Nov 2026" */
export function formatAppointzaDate(value: Date | string | number | null | undefined): string {
  const date = parseAppointzaDateTime(value);
  if (!date) return "";
  return new Intl.DateTimeFormat("en-IN", {
    timeZone: IST,
    weekday: "short",
    day: "numeric",
    month: "short",
    year: "numeric",
  }).format(date).replace(/,\s*(\d{4})$/, " $1");
}

/** e.g. "3:00 PM" — accepts Date, ISO, or "15:00:00" / "15:00" time strings. */
export function formatAppointzaTime(value: Date | string | number | null | undefined): string {
  if (value == null || value === "") return "";

  if (typeof value === "string") {
    const timeOnly = value.trim().match(/^(\d{1,2}):(\d{2})(?::(\d{2}))?$/);
    if (timeOnly) {
      const hours = Number(timeOnly[1]);
      const minutes = Number(timeOnly[2]);
      if (hours >= 0 && hours < 24 && minutes >= 0 && minutes < 60) {
        const d = new Date(2000, 0, 1, hours, minutes, 0);
        return new Intl.DateTimeFormat("en-IN", {
          hour: "numeric",
          minute: "2-digit",
          hour12: true,
        }).format(d).replace(/\b(am|pm)\b/i, (period) => period.toUpperCase());
      }
    }
  }

  const date = parseAppointzaDateTime(value);
  if (!date) return String(value);
  return new Intl.DateTimeFormat("en-IN", {
    timeZone: IST,
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
  }).format(date).replace(/\b(am|pm)\b/i, (period) => period.toUpperCase());
}

/** e.g. "Thu, 19 Nov 2026 · 3:00 PM" */
export function formatAppointzaDateTime(value: Date | string | number | null | undefined): string {
  const date = parseAppointzaDateTime(value);
  if (!date) return "";
  return `${formatAppointzaDate(date)} · ${formatAppointzaTime(date)}`;
}

/** Always shows ₹, Indian grouping. */
export function formatAppointzaInr(amount: number | string | null | undefined): string {
  const n = typeof amount === "string" ? Number(amount) : Number(amount ?? 0);
  const safe = Number.isFinite(n) ? n : 0;
  return `₹${safe.toLocaleString("en-IN", { maximumFractionDigits: 2 })}`;
}

/** Map backend stay/room enum values consistently to human labels (never raw snake_case). */
export function formatRoomStayStatus(status: string | null | undefined, closed?: boolean): string {
  const normalized = (status || "").trim().toLowerCase();
  if (!normalized) return closed ? "Completed" : "Reserved";
  switch (normalized) {
    case "reserved":
      return "Reserved";
    case "confirmed":
      return "Confirmed";
    case "checked_in":
    case "occupied":
      return "Checked in";
    case "checked_out":
    case "completed":
      return "Completed";
    case "cancelled":
    case "canceled":
      return "Cancelled";
    case "no_show":
    case "noshow":
      return "No-show";
    case "checkout_pending":
      return "Check-out pending";
    case "modification_requested":
      return "Modification requested";
    case "available":
      return "Available";
    case "cleaning":
      return "Cleaning";
    case "maintenance":
      return "Maintenance";
    case "blocked":
      return "Out of Service";
    case "hold":
      return "Hold";
    default:
      return normalized.replace(/_/g, " ").replace(/\b\w/g, (c) => c.toUpperCase());
  }
}
