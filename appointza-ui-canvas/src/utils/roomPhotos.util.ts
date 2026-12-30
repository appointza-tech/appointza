import { environment } from "@/utils/environment";

export type RoomPhotoSize = "thumb" | "detail";

function clean(value: unknown): string {
  if (typeof value === "number" && Number.isFinite(value)) return value > 0 ? String(value) : "";
  if (typeof value !== "string") return "";
  const v = value.trim();
  return v === "0" ? "" : v;
}

/** Main photo first, then the rest of the gallery without duplicates. */
export function collectRoomPhotos(mainPhoto: unknown, gallery?: unknown): string[] {
  const result: string[] = [];
  const add = (value: unknown) => {
    const v = clean(value);
    if (v && !result.includes(v)) result.push(v);
  };
  add(mainPhoto);
  if (Array.isArray(gallery)) gallery.forEach(add);
  return result;
}

export function roomPhotoUrl(value: string, size: RoomPhotoSize = "thumb", apiBase: string = environment.baseurl || ""): string {
  const v = clean(value);
  if (!v) return "";
  const width = size === "thumb" ? 400 : 960;
  if (/^\d+$/.test(v)) return apiBase.replace(/\/+$/, "") + "/api/Files/Get?id=" + v + "&w=" + width;
  if (/\/api\/Files\/Get\?id=\d+$/i.test(v)) return v + "&w=" + width;
  if (/^https?:\/\//i.test(v)) return v;
  if (v.startsWith("/") && !v.startsWith("//")) return v;
  return "";
}

export function roomPhotoName(room: { room_name?: string | null; room_number?: string | null }): string {
  return room.room_name?.trim() || ("Room " + (room.room_number || "").trim()).trim();
}
