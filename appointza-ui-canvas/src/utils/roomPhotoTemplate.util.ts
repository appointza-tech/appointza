import type { TemplateRoomItem } from "@/utils/hospitalityTemplate.util";
import { collectRoomPhotos, roomPhotoUrl } from "@/utils/roomPhotos.util";

function escapeHtml(value: string): string {
  return value
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

const frame = "position:relative;width:100%;aspect-ratio:4/3;overflow:hidden;background:#f1f5f9;border-radius:8px;";
const image = "display:block;width:100%;height:100%;aspect-ratio:4/3;object-fit:cover;background:#f1f5f9;";

function img(url: string, name: string): string {
  return '<img src="' + escapeHtml(url) + '" alt="' + escapeHtml(name) + '" loading="lazy" decoding="async" data-room-photo="1" style="' + image + '" />';
}

export function buildTemplateRoomPhotoHtml(urls: string[], name: string): string {
  if (urls.length === 0) {
    return '<div data-room-photos="1"><div role="img" aria-label="' + escapeHtml(name) + '" style="' + frame +
      'display:flex;align-items:center;justify-content:center;color:#64748b;font-size:0.85rem;">No photo</div></div>';
  }
  if (urls.length === 1) {
    return '<div data-room-photos="1" style="' + frame + '">' + img(urls[0], name) + "</div>";
  }
  return '<div data-room-photos="1" role="region" aria-label="' + escapeHtml(name) + '" tabindex="0" style="display:flex;width:100%;overflow-x:auto;scroll-snap-type:x mandatory;border-radius:8px;">' +
    urls.map((url) => '<div style="' + frame + 'flex:0 0 100%;scroll-snap-align:start;">' + img(url, name) + "</div>").join("") +
    "</div>";
}

export function templateRoomPhotoUrls(mainPhoto: unknown, gallery: unknown, apiBase: string): string[] {
  return collectRoomPhotos(mainPhoto, gallery)
    .map((photo) => roomPhotoUrl(photo, "thumb", apiBase))
    .filter(Boolean);
}

const token = "{{room.image_html}}";

export function prepareTemplateRoomPhotos(loop: string, room: TemplateRoomItem): string {
  let rendered = false;
  let result = loop.replace(/<img\b[^>]*>/gi, (tag) => {
    if (rendered) return tag;
    if (!/\{\{(?:room\.main_photo|room\.image_url|image_url|room\.image_html)\}\}/.test(tag)) return tag;
    rendered = true;
    return token;
  });

  const hasPhotoToken = ["{{room.main_photo}}", "{{room.image_url}}", "{{image_url}}", token]
    .some((t) => loop.includes(t));
  if (!rendered && !hasPhotoToken) {
    const container = /^\s*<(article|div|li|a)\b[^>]*>/i.exec(result);
    result = container
      ? result.slice(0, container[0].length) + token + result.slice(container[0].length)
      : token + result;
  }

  const url = room.image_url ?? room.main_photo;
  return result
    .replaceAll(token, room.image_html ?? buildTemplateRoomPhotoHtml(url ? [url] : [], room.name))
    .replaceAll("{{room.image_url}}", escapeHtml(url))
    .replaceAll("{{image_url}}", escapeHtml(url))
    .replaceAll("{{room.image_alt}}", escapeHtml(room.name));
}
