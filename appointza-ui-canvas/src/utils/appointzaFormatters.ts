/** Shared IST-facing date/time/money formatters for Appointza UI. */

const IST = "Asia/Kolkata";

const DATE_ONLY_RE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** Parse a calendar yyyy-MM-dd without timezone shift (never `new Date("yyyy-MM-dd")`). */
export function parseAppointzaDateOnlyParts(
  value: string | null | undefined,
): { year: number; month: number; day: number } | null {
  if (value == null || value === "") return null;
  const match = String(value).trim().slice(0, 10).match(DATE_ONLY_RE);
  if (!match) return null;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  if (!Number.isFinite(year) || month < 1 || month > 12 || day < 1 || day > 31) return null;
  return { year, month, day };
}

function formatAppointzaDateFromParts(year: number, month: number, day: number): string {
  // UTC noon + UTC zone keeps the calendar day stable across locales.
  const date = new Date(Date.UTC(year, month - 1, day, 12, 0, 0));
  return new Intl.DateTimeFormat("en-IN", {
    timeZone: "UTC",
    weekday: "short",
    day: "numeric",
    month: "short",
    year: "numeric",
  })
    .format(date)
    .replace(/,\s*(\d{4})$/, " $1");
}

/** Chart / compact tick: "8 Dec" from a yyyy-MM-dd (or Date). */
export function formatAppointzaDayMonth(value: Date | string | number | null | undefined): string {
  if (typeof value === "string") {
    const parts = parseAppointzaDateOnlyParts(value.slice(0, 10));
    if (parts) {
      const date = new Date(Date.UTC(parts.year, parts.month - 1, parts.day, 12, 0, 0));
      return new Intl.DateTimeFormat("en-IN", {
        timeZone: "UTC",
        day: "numeric",
        month: "short",
      }).format(date);
    }
  }
  const date = parseAppointzaDateTime(value);
  if (!date) return "";
  return new Intl.DateTimeFormat("en-IN", {
    timeZone: IST,
    day: "numeric",
    month: "short",
  }).format(date);
}

/** Chart tick for a short week range: "Tue 8". */
export function formatAppointzaWeekdayDay(value: Date | string | number | null | undefined): string {
  if (typeof value === "string") {
    const parts = parseAppointzaDateOnlyParts(value.slice(0, 10));
    if (parts) {
      const date = new Date(Date.UTC(parts.year, parts.month - 1, parts.day, 12, 0, 0));
      return new Intl.DateTimeFormat("en-IN", {
        timeZone: "UTC",
        weekday: "short",
        day: "numeric",
      }).format(date);
    }
  }
  const date = parseAppointzaDateTime(value);
  if (!date) return "";
  return new Intl.DateTimeFormat("en-IN", {
    timeZone: IST,
    weekday: "short",
    day: "numeric",
  }).format(date);
}

export function parseAppointzaDateTime(value: Date | string | number | null | undefined): Date | null {
  if (value == null || value === "") return null;
  if (typeof value === "string") {
    const trimmed = value.trim();
    const dateOnly = parseAppointzaDateOnlyParts(trimmed.slice(0, 10));
    // Pure yyyy-MM-dd (optional trailing time omitted): calendar date, no TZ shift.
    if (dateOnly && (trimmed.length === 10 || /^\d{4}-\d{2}-\d{2}$/.test(trimmed))) {
      return new Date(Date.UTC(dateOnly.year, dateOnly.month - 1, dateOnly.day, 12, 0, 0));
    }
  }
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

/**
 * e.g. "Thu, 19 Nov 2026".
 * Date-only `yyyy-MM-dd` strings use the calendar-day path (no timezone wobble).
 */
export function formatAppointzaDate(value: Date | string | number | null | undefined): string {
  if (typeof value === "string") {
    const parts = parseAppointzaDateOnlyParts(value.trim().slice(0, 10));
    if (parts && (/^\d{4}-\d{2}-\d{2}$/.test(value.trim()) || value.trim().length === 10)) {
      return formatAppointzaDateFromParts(parts.year, parts.month, parts.day);
    }
    // "yyyy-MM-ddTHH:mm..." still goes through parseAppointzaDateTime below.
    if (parts && /^\d{4}-\d{2}-\d{2}/.test(value.trim()) && !/[T ]\d{2}:\d{2}/.test(value.trim())) {
      return formatAppointzaDateFromParts(parts.year, parts.month, parts.day);
    }
  }
  const date = parseAppointzaDateTime(value);
  if (!date) return "";
  // Dates constructed as UTC noon for date-only stay on the UTC calendar day.
  if (
    date.getUTCHours() === 12 &&
    date.getUTCMinutes() === 0 &&
    date.getUTCSeconds() === 0 &&
    date.getUTCMilliseconds() === 0
  ) {
    return formatAppointzaDateFromParts(
      date.getUTCFullYear(),
      date.getUTCMonth() + 1,
      date.getUTCDate(),
    );
  }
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
