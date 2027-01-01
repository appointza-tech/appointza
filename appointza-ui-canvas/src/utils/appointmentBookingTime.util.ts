import { isToday } from "date-fns";

/** Parses .NET TimeSpan JSON (e.g. "23:15:00", "1.00:00:00") into milliseconds from midnight. */
export function parseDotNetTimeSpanToMilliseconds(span: unknown): number | null {
  if (span == null) return null;
  const s = String(span).trim();
  if (!s) return null;
  const withDays = /^(-?)(\d+)\.(\d{2}):(\d{2}):(\d{2})/.exec(s);
  if (withDays) {
    const sign = withDays[1] === "-" ? -1 : 1;
    const days = parseInt(withDays[2], 10);
    const hh = parseInt(withDays[3], 10);
    const mm = parseInt(withDays[4], 10);
    const ss = parseInt(withDays[5], 10);
    return sign * ((days * 24 + hh) * 3600 + mm * 60 + ss) * 1000;
  }
  const hms = /^(-?)(\d{1,2}):(\d{2}):(\d{2})/.exec(s);
  if (hms) {
    const sign = hms[1] === "-" ? -1 : 1;
    const hh = parseInt(hms[2], 10);
    const mm = parseInt(hms[3], 10);
    const ss = parseInt(hms[4], 10);
    return sign * (hh * 3600 + mm * 60 + ss) * 1000;
  }
  return null;
}

/** Start instant of a slot on the given calendar day (local), using the same time encoding as the API. */
function getSlotStartOnCalendarDay(
  selectedDate: Date,
  fromtime: string | undefined | null,
): Date | null {
  const day = new Date(selectedDate);
  day.setHours(0, 0, 0, 0);

  if (fromtime == null || String(fromtime).trim() === "") return null;

  const ms = parseDotNetTimeSpanToMilliseconds(fromtime);
  if (ms != null && Number.isFinite(ms)) {
    return new Date(day.getTime() + ms);
  }

  const s = String(fromtime).trim();
  const hms = /^(\d{1,2}):(\d{2})(?::(\d{2}))?/.exec(s);
  if (hms) {
    const d = new Date(day);
    d.setHours(
      parseInt(hms[1], 10),
      parseInt(hms[2], 10),
      parseInt(hms[3] || "0", 10),
      0,
    );
    return d;
  }

  return null;
}

/** True when the selected day is today (local) and the slot start is not after "now". */
export function isTimeSlotInPastForToday(
  selectedDate: Date,
  fromtime: string | undefined | null,
  now: Date = new Date(),
): boolean {
  if (!fromtime || !isToday(selectedDate)) return false;
  const start = getSlotStartOnCalendarDay(selectedDate, fromtime);
  if (!start) return false;
  return start.getTime() <= now.getTime();
}

/** Returns YYYY-MM-DD and minutes-since-midnight in Asia/Kolkata (IST, UTC+05:30). */
function getIstDateAndMinutes(date: Date): { dateKey: string; minutes: number } {
  const istMs = date.getTime() + (5 * 60 + 30) * 60 * 1000;
  const ist = new Date(istMs);
  const y = ist.getUTCFullYear();
  const m = String(ist.getUTCMonth() + 1).padStart(2, "0");
  const d = String(ist.getUTCDate()).padStart(2, "0");
  const minutes = ist.getUTCHours() * 60 + ist.getUTCMinutes() + ist.getUTCSeconds() / 60;
  return { dateKey: `${y}-${m}-${d}`, minutes };
}

/** True when selectedDate is today in IST and the slot start time has already passed in IST. */
export function countDaySlotStats(
  slots: { remaining?: number; capacity?: number; fromtime?: unknown }[],
  selectedDate: Date,
  now: Date = new Date(),
): { availableSeats: number; bookedSeats: number } {
  let availableSeats = 0;
  let bookedSeats = 0;
  for (const slot of slots) {
    const from = typeof slot.fromtime === "string" ? slot.fromtime : undefined;
    if (isTimeSlotInPastForTodayIst(selectedDate, from, now)) continue;
    const remaining = Math.max(0, slot.remaining ?? 0);
    const capacity = Math.max(0, slot.capacity ?? 0);
    availableSeats += remaining;
    bookedSeats += Math.max(0, capacity - remaining);
  }
  return { availableSeats, bookedSeats };
}

export function isTimeSlotInPastForTodayIst(
  selectedDate: Date,
  fromtime: string | undefined | null,
  now: Date = new Date(),
): boolean {
  if (!fromtime) return false;
  const selectedKey = `${selectedDate.getFullYear()}-${String(selectedDate.getMonth() + 1).padStart(2, "0")}-${String(selectedDate.getDate()).padStart(2, "0")}`;
  const { dateKey: todayIstKey, minutes: nowIstMinutes } = getIstDateAndMinutes(now);
  if (selectedKey < todayIstKey) return true;
  if (selectedKey > todayIstKey) return false;
  const ms = parseDotNetTimeSpanToMilliseconds(fromtime);
  if (ms != null && Number.isFinite(ms)) {
    return ms / 60000 <= nowIstMinutes;
  }
  const m = /^(\d{1,2}):(\d{2})(?::(\d{2}))?/.exec(String(fromtime).trim());
  if (!m) return false;
  const slotMinutes = parseInt(m[1], 10) * 60 + parseInt(m[2], 10) + parseInt(m[3] || "0", 10) / 60;
  return slotMinutes <= nowIstMinutes;
}
