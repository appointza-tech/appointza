import { prepareTemplateRoomPhotos } from "@/utils/roomPhotoTemplate.util";
import { SiteDetailsItem } from "@/models/sitedetail.model";
import { environment, getUiBaseUrl } from "@/utils/environment";
import { injectContactFormSupport } from "@/utils/templateContactForm.util";
import {
  buildBookAppointmentPath,
  buildStayBookPath,
  injectTemplateNavScript,
} from "@/utils/templateBookingNav.util";
import { getServiceStartingPrice } from "@/utils/servicePricing.util";
import { toDateOnlyString } from "@/utils/eventDate.util";
import {
  buildHospitalityPolicyTokens,
  buildTemplateFoodMenu,
  buildTemplateGuestServices,
  buildTemplateNearbyPlaces,
  buildTemplatePackages,
  buildTemplateRooms,
  extractHospitalityFromSite,
  formatPublicInrPrice,
} from "@/utils/hospitalityTemplate.util";
import { formatAppointzaTime } from "@/utils/appointzaFormatters";
import { normalizeGoogleMapsHref } from "@/utils/googleMapsHref.util";

/** Number-only INR formatting — templates usually already include the ₹ prefix. */
function preferPublicDisplayName(organisationName?: string | null, locationName?: string | null): string {
  const organisation = (organisationName || "").trim();
  const location = (locationName || "").trim();
  if (!location) return organisation;
  const legal = /\b(private\s+limited|pvt\.?\s*ltd\.?|opc|llp|limited|ltd\.?)\b/i;
  if (legal.test(organisation) && !legal.test(location)) return location;
  return organisation || location;
}

const formatInrAmount = (amount: unknown): string => {
  const n = typeof amount === "string" ? Number(amount.replace(/[^\d.-]/g, "")) : Number(amount);
  const safe = Number.isFinite(n) ? n : 0;
  return safe.toLocaleString("en-IN", { maximumFractionDigits: 2 });
};

const formatDisplayTime = (value: unknown): string => {
  const formatted = formatAppointzaTime(value as string | Date | null | undefined);
  return formatted || String(value ?? "");
};

const replaceToken = (html: string, token: string, value: string | number | null | undefined) => {
  const safeValue = value === null || value === undefined ? "" : String(value);
  const escapedToken = token.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  return html.replace(new RegExp(`\\{\\{\\s*${escapedToken}\\s*\\}\\}`, "g"), safeValue);
};

const renderConditionalBlock = (html: string, blockName: string, shouldRender: boolean) => {
  const regex = new RegExp(`\\{\\{#${blockName}\\}\\}([\\s\\S]*?)\\{\\{\\/${blockName}\\}\\}`, "g");
  return html.replace(regex, (_match, innerContent) => (shouldRender ? innerContent : ""));
};

/** Rewrites every `start…end` section (a page may contain the same block more than once). */
const replaceEverySection = (
  template: string,
  startMarker: string,
  endMarker: string,
  render: (inner: string) => string,
) => {
  let output = "";
  let cursor = 0;
  while (cursor < template.length) {
    const startIdx = template.indexOf(startMarker, cursor);
    if (startIdx < 0) break;
    const endIdx = template.indexOf(endMarker, startIdx + startMarker.length);
    if (endIdx < 0) break;
    output += template.slice(cursor, startIdx);
    output += render(template.slice(startIdx + startMarker.length, endIdx));
    cursor = endIdx + endMarker.length;
  }
  output += template.slice(cursor);
  return output.replaceAll(startMarker, "").replaceAll(endMarker, "");
};

export const applyConditionalSection = (
  template: string,
  startMarker: string,
  endMarker: string,
  keepContent: boolean,
) => replaceEverySection(template, startMarker, endMarker, (inner) => (keepContent ? inner : ""));

const SCROLLED_HEADER_FIX_SNIPPET = '<style id="appointza-scrolled-header-fix">\n' +
  'section[id] { scroll-margin-top: 88px; }\n' +
  'header.az-header-scrolled, nav.az-header-scrolled {\n' +
  '  background: rgba(15, 23, 42, 0.94) !important;\n' +
  '  backdrop-filter: blur(10px) !important;\n' +
  '  -webkit-backdrop-filter: blur(10px) !important;\n' +
  '  box-shadow: 0 2px 14px rgba(0, 0, 0, 0.16) !important;\n' +
  '  color: #ffffff !important;\n' +
  '  z-index: 1000 !important;\n' +
  '}\n' +
  'header.az-header-scrolled a:not([class*="btn"]):not([class*="cta"]),\n' +
  'header.az-header-scrolled span,\n' +
  'header.az-header-scrolled h1,\n' +
  'header.az-header-scrolled h2,\n' +
  'nav.az-header-scrolled a:not([class*="btn"]):not([class*="cta"]),\n' +
  'nav.az-header-scrolled span {\n' +
  '  color: #ffffff !important;\n' +
  '}\n' +
  '</style>\n' +
  '<script>\n' +
  '(function(){\n' +
  '  function isTransparentBg(bg){\n' +
  '    if(!bg || bg === "transparent") return true;\n' +
  '    var m = bg.match(/rgba?\\(\\s*\\d+\\s*,\\s*\\d+\\s*,\\s*\\d+(?:\\s*,\\s*([0-9.]+))?\\s*\\)/i);\n' +
  '    if(!m) return false;\n' +
  '    return m[1] !== undefined && parseFloat(m[1]) < 0.7;\n' +
  '  }\n' +
  '  function init(){\n' +
  '    var headers = Array.prototype.slice.call(document.querySelectorAll("header, nav")).filter(function(el){\n' +
  '      var cs = window.getComputedStyle(el);\n' +
  '      return (cs.position === "fixed" || cs.position === "sticky") && isTransparentBg(cs.backgroundColor);\n' +
  '    });\n' +
  '    if(!headers.length) return;\n' +
  '    function update(){\n' +
  '      var scrolled = window.scrollY > 24;\n' +
  '      headers.forEach(function(el){ el.classList.toggle("az-header-scrolled", scrolled); });\n' +
  '    }\n' +
  '    update();\n' +
  '    window.addEventListener("scroll", update, { passive: true });\n' +
  '  }\n' +
  '  if(document.readyState === "loading"){ document.addEventListener("DOMContentLoaded", init); } else { init(); }\n' +
  '})();\n' +
  '</script>';

const EMPTY_LOOP_SENTINEL = "<!--az-empty-loop-->";

function stripEmptyDataSections(html: string): string {
  if (!html || !html.includes(EMPTY_LOOP_SENTINEL)) return html;
  const cleaned = html.replace(
    /<section\b[^>]*>(?:(?!(?:<\/?section\b))[\s\S])*?<!--az-empty-loop-->(?:(?!(?:<\/?section\b))[\s\S])*?<\/section>/gi,
    (block) => {
      if (/<(?:form|iframe|article)\b|\/book\?|\/book-appointment\/|\/user\/events\//i.test(block)) {
        return block.replaceAll(EMPTY_LOOP_SENTINEL, "");
      }
      return "";
    },
  );
  return cleaned.replaceAll(EMPTY_LOOP_SENTINEL, "");
}

function injectScrolledHeaderContrastFix(html: string): string {
  if (!html || /appointza-scrolled-header-fix/i.test(html)) return html;
  const idx = html.toLowerCase().lastIndexOf("</body>");
  return idx >= 0
    ? html.slice(0, idx) + SCROLLED_HEADER_FIX_SNIPPET + html.slice(idx)
    : html + SCROLLED_HEADER_FIX_SNIPPET;
}

export const applyLoopSection = <T>(
  template: string,
  startMarker: string,
  endMarker: string,
  items: T[],
  renderItem: (loopTemplate: string, item: T) => string
) =>
  replaceEverySection(template, startMarker, endMarker, (loopTemplate) =>
    (items ?? []).map((item) => renderItem(loopTemplate, item)).join(""),
  );

const applyLoopSectionTracked = <T>(
  template: string,
  startMarker: string,
  endMarker: string,
  items: T[],
  renderItem: (loopTemplate: string, item: T) => string
) =>
  replaceEverySection(template, startMarker, endMarker, (loopTemplate) => {
    const list = items ?? [];
    if (list.length === 0) return EMPTY_LOOP_SENTINEL;
    return list.map((item) => renderItem(loopTemplate, item)).join("");
  });

const formatDateValue = (value: unknown) => {
  if (!value) {
    return "";
  }
  return toDateOnlyString(value as string | Date | null) ?? String(value);
};

const buildFileGetUrl = (filesApiBaseUrl: string, fileId: number): string =>
  fileId > 0 ? `${filesApiBaseUrl}/api/Files/Get?id=${fileId}` : "";

/**
 * Templates often use `{{environment.baseurl}}/api/Files/Get?id={{token}}`.
 * After baseurl is applied, replacing the path with a *full* URL doubles the host.
 * Swap only the id in Files/Get paths; bare `{{token}}` still becomes a full URL.
 */
const bindFileIdToken = (
  html: string,
  token: string,
  fileId: number,
  fileUrl: string,
): string => {
  const placeholder = `{{${token}}}`;
  let out = html;
  if (fileId > 0) {
    out = out.replaceAll(`/api/Files/Get?id=${placeholder}`, `/api/Files/Get?id=${fileId}`);
  }
  out = out.replaceAll(placeholder, fileId > 0 ? fileUrl : "");
  return out;
};

/** When a custom/AI template omits event image tokens, still show the event photo. */
const injectEventImageIfMissing = (loopTemplate: string, eventImageUrl: string): string => {
  if (!eventImageUrl) return loopTemplate;
  if (/\{\{\s*#?event_image|EVENT_IMAGE/i.test(loopTemplate)) return loopTemplate;

  const img = `<img class="event-card-image" src="${eventImageUrl}" alt="" loading="lazy" style="width:100%;max-height:220px;object-fit:cover;border-radius:12px;margin-bottom:0.75rem;" />`;
  const withCardClass = loopTemplate.replace(
    /<(article|div)([^>]*class=["'][^"']*event-card[^"']*["'][^>]*)>/i,
    `<$1$2>${img}`,
  );
  if (withCardClass !== loopTemplate) return withCardClass;

  return loopTemplate.replace(/<(article|div)(\b[^>]*)>/i, `<$1$2>${img}`);
};

const resolveServiceImageId = (service: unknown): number => {
  const record = service as {
    service_image_id?: number;
    imageid?: number;
    attributes?: { ImageIds?: number[] };
  };
  const fromAttributes = record.attributes?.ImageIds?.find((id) => (id ?? 0) > 0);
  if (fromAttributes && fromAttributes > 0) return fromAttributes;
  const direct = Number(record.service_image_id || record.imageid || 0);
  return direct > 0 ? direct : 0;
};

const resolveEventImageId = (evt: Record<string, unknown>): number => {
  const fromList = (evt.images as { ImageIds?: number[] } | undefined)?.ImageIds?.find(
    (id) => (id ?? 0) > 0,
  );
  if (fromList && fromList > 0) return fromList;
  const direct = Number(evt.event_image_id || evt.imageid || evt.image_id || 0);
  return direct > 0 ? direct : 0;
};

const buildVideoEmbedUrl = (raw: string): string => {
  try {
    const url = new URL(raw);
    if (url.protocol !== "http:" && url.protocol !== "https:") return "";
    const host = url.hostname.toLowerCase().replace(/^www\./, "");
    if (host === "youtu.be") {
      const id = url.pathname.split("/").filter(Boolean)[0] || "";
      return /^[\w-]{6,}$/.test(id) ? `https://www.youtube-nocookie.com/embed/${id}` : "";
    }
    if (host === "youtube.com" || host === "m.youtube.com") {
      const pathParts = url.pathname.split("/").filter(Boolean);
      const id =
        url.searchParams.get("v") ||
        (["embed", "shorts", "live"].includes(pathParts[0]) ? pathParts[1] : "") ||
        "";
      return /^[\w-]{6,}$/.test(id) ? `https://www.youtube-nocookie.com/embed/${id}` : "";
    }
    if (host === "vimeo.com" || host === "player.vimeo.com") {
      const id = url.pathname.split("/").filter(Boolean).find((part) => /^\d+$/.test(part)) || "";
      return id ? `https://player.vimeo.com/video/${id}` : "";
    }
    return url.toString();
  } catch {
    return "";
  }
};

const resolveSiteOrganisationId = (siteData: SiteDetailsItem): number => {
  const fromOrg = siteData.organisationdetail?.id ?? 0;
  if (fromOrg > 0) return fromOrg;
  const fromLocation = siteData.locationdetail?.organisationid ?? 0;
  return fromLocation > 0 ? fromLocation : 0;
};

const PLACEHOLDER_ABOUT_SNIPPETS = [
  "Write a short story about your business",
  "Tell customers about your business",
  "This text is saved in the template",
];

const formatServiceDuration = (rawMinutes: unknown): string => {
  const mins = Number(rawMinutes);
  if (!Number.isFinite(mins) || mins <= 0) return "";
  if (mins < 60) return `${mins} min`;
  const hrs = Math.floor(mins / 60);
  const rem = mins % 60;
  return rem === 0 ? `${hrs} hr` : `${hrs} hr ${rem} min`;
};

const formatTime12h = (raw: unknown): string => {
  const value = String(raw ?? "").trim();
  if (!value) return "";
  const match = value.match(/^(\d{1,2}):(\d{2})(?::\d{2})?$/);
  if (!match) return value;
  const h24 = parseInt(match[1], 10);
  const m = parseInt(match[2], 10);
  if (Number.isNaN(h24) || Number.isNaN(m) || h24 > 23 || m > 59) return value;
  const suffix = h24 >= 12 ? "PM" : "AM";
  const h12 = h24 % 12 === 0 ? 12 : h24 % 12;
  return `${h12}:${String(m).padStart(2, "0")} ${suffix}`;
};

export const renderSiteTemplateHtml = (
  templateHtml: string,
  siteData: SiteDetailsItem,
  options?: { isEditorPreview?: boolean },
): string => {
  const isEditorPreview = options?.isEditorPreview === true;
  let html = templateHtml || "";
  const organisationId = resolveSiteOrganisationId(siteData);
  const frontendBaseUrl = window.location.origin;
  const normalizedBaseUrl = (environment.baseurl || "").replace(/\/+$/, "");
  const filesApiBaseUrl = normalizedBaseUrl || frontendBaseUrl;
  const fallbackImageUrl = `${window.location.origin}/placeholder.svg`;

  html = replaceToken(html, "environment.baseurl", filesApiBaseUrl);

  html = replaceToken(
    html,
    "organisationdetail.name",
    preferPublicDisplayName(siteData.organisationdetail?.name, siteData.locationdetail?.name),
  );
  html = replaceToken(html, "organisationdetail.id", organisationId);
  html = replaceToken(html, "organisationdetail.tagline", siteData.organisationdetail?.tagline);
  html = replaceToken(html, "organisationdetail.organisationlogo", siteData.organisationdetail?.organisationlogo);
  const logoId = Number(siteData.organisationdetail?.organisationlogo) || 0;
  const organisationLogoUrl =
    logoId > 0 ? `${filesApiBaseUrl}/api/Files/Get?id=${logoId}` : "";
  html = replaceToken(html, "ORGANISATION_LOGO_URL", organisationLogoUrl);
  html = replaceToken(html, "organisationdetail.notes", siteData.organisationdetail?.notes);
  html = replaceToken(html, "organisation.notes", siteData.organisationdetail?.notes);
  html = replaceToken(html, "OrganisationNotes", siteData.organisationdetail?.notes);
  const gstNumber = (siteData.organisationdetail?.gstnumber || "").trim();
  for (const token of ["organisationdetail.gstnumber", "organisationgstnumber", "organizationgstnumber", "gstnumber"]) {
    html = replaceToken(html, token, gstNumber);
  }
  const locationEmail =
    (siteData.locationdetail as { email?: string } | undefined)?.email?.trim() ||
    (siteData.organisationdetail as { email?: string } | undefined)?.email?.trim() ||
    "";
  for (const token of ["organisationemail", "organizationemail"]) {
    html = replaceToken(html, token, locationEmail);
    html = applyConditionalSection(html, `{{#${token}}}`, `{{/${token}}}`, !!locationEmail);
  }

  html = replaceToken(html, "currentyear", new Date().getFullYear());
  const bookPath = buildBookAppointmentPath(organisationId, siteData.locationdetail?.id || 0);
  html = replaceToken(html, "BOOKNOWURL", `${getUiBaseUrl()}${bookPath}`);
  const stayBookPath = buildStayBookPath(organisationId, siteData.locationdetail?.id || 0);
  html = replaceToken(html, "STAY_BOOK_URL", `${getUiBaseUrl()}${stayBookPath}`);

  html = replaceToken(html, "locationdetail.name", siteData.locationdetail?.name);
  html = replaceToken(html, "locationdetail.id", siteData.locationdetail?.id);
  const rawAddress1 = (siteData.locationdetail?.addressline1 || "").trim();
  const rawAddress2 = (siteData.locationdetail?.addressline2 || "").trim();
  const address1 =
    rawAddress1 && rawAddress2 && rawAddress2.toLowerCase().includes(rawAddress1.toLowerCase())
      ? rawAddress2
      : rawAddress1;
  const address2 =
    rawAddress1 && rawAddress2 && rawAddress1.toLowerCase().includes(rawAddress2.toLowerCase())
      ? ""
      : rawAddress1 && rawAddress2 && rawAddress2.toLowerCase().includes(rawAddress1.toLowerCase())
        ? ""
        : rawAddress2;
  html = replaceToken(html, "locationdetail.addressline1", address1);
  html = replaceToken(html, "locationdetail.addressline2", address2);
  html = replaceToken(html, "locationdetail.city", siteData.locationdetail?.city);
  html = replaceToken(html, "locationdetail.state", siteData.locationdetail?.state);
  html = replaceToken(html, "locationdetail.country", siteData.locationdetail?.country);
  html = replaceToken(html, "locationdetail.pincode", siteData.locationdetail?.pincode);
  html = replaceToken(html, "locationdetail.latitude", siteData.locationdetail?.latitude);
  html = replaceToken(html, "locationdetail.longitude", siteData.locationdetail?.longitude);
  const locationMapsHref = normalizeGoogleMapsHref({
    googlelocation: siteData.locationdetail?.googlelocation,
    geolocation_url: (siteData.locationdetail as { geolocation_url?: string } | undefined)
      ?.geolocation_url,
    latitude: siteData.locationdetail?.latitude,
    longitude: siteData.locationdetail?.longitude,
    addressline1: siteData.locationdetail?.addressline1,
    addressline2: siteData.locationdetail?.addressline2,
    city: siteData.locationdetail?.city,
    state: siteData.locationdetail?.state,
    country: siteData.locationdetail?.country,
    pincode: siteData.locationdetail?.pincode,
  });
  // Templates use googlelocation as <a href> — always emit an absolute Google Maps URL.
  html = replaceToken(html, "locationdetail.googlelocation", locationMapsHref);
  html = replaceToken(html, "locationdetail.geolocation_url", locationMapsHref);
  const locationPhone = String(
    (siteData.locationdetail as unknown as { whatsapp_mobile?: string; mobile?: string })
      ?.whatsapp_mobile ||
      (siteData.locationdetail as unknown as { mobile?: string })?.mobile ||
      "",
  ).trim();
  html = replaceToken(html, "locationdetail.mobile", locationPhone);
  html = applyConditionalSection(html, "{{#hasphone}}", "{{/hasphone}}", !!locationPhone);

  const orgNotes = String(siteData.organisationdetail?.notes || "").trim();
  const hasRealAbout =
    isEditorPreview ||
    (!!orgNotes &&
      !PLACEHOLDER_ABOUT_SNIPPETS.some((snippet) =>
        orgNotes.toLowerCase().includes(snippet.toLowerCase()),
      ));
  html = applyConditionalSection(html, "{{#hasabout}}", "{{/hasabout}}", hasRealAbout);

  // Resolve conditional blocks BEFORE stripping any markers so they render correctly.
  const hasGoogleMapsLink = !!locationMapsHref;
  const hasCoordinates =
    (siteData.locationdetail?.latitude ?? 0) !== 0 ||
    (siteData.locationdetail?.longitude ?? 0) !== 0;
  const hasCountry = !!siteData.locationdetail?.country;
  const hasAddressLine2 = !!(siteData.locationdetail?.addressline2);

  html = renderConditionalBlock(html, "googlemaps", hasGoogleMapsLink);
  html = renderConditionalBlock(html, "coordinates", hasCoordinates);
  html = renderConditionalBlock(html, "coordnates", hasCoordinates);
  html = renderConditionalBlock(html, "country", hasCountry);
  html = renderConditionalBlock(html, "addressline2", hasAddressLine2);

  html = applyConditionalSection(
    html,
    "{{#organizationlogo}}",
    "{{/organizationlogo}}",
    (siteData.organisationdetail?.organisationlogo || 0) > 0
  );

  // Strip any remaining bare markers that weren't handled above.
  html = html.replaceAll("{{#customurl}}", "").replaceAll("{{/customurl}}", "");
  const hasGst = !!(siteData.organisationdetail?.gstnumber || "").trim();
  html = applyConditionalSection(html, "{{#gstnumber}}", "{{/gstnumber}}", hasGst);

  const locationVideoUrls = (
    (siteData.locationdetail?.attributes as { video_urls?: unknown } | undefined)?.video_urls ?? []
  );
  const locationVideos = Array.isArray(locationVideoUrls)
    ? locationVideoUrls
        .filter((url): url is string => typeof url === "string" && !!buildVideoEmbedUrl(url))
        .slice(0, 12)
    : [];
  html = applyConditionalSection(
    html,
    "{{#haslocationvideos}}",
    "{{/haslocationvideos}}",
    locationVideos.length > 0,
  );
  html = applyLoopSectionTracked(
    html,
    "{{#locationvideos}}",
    "{{/locationvideos}}",
    locationVideos,
    (loopTemplate, videoUrl) =>
      loopTemplate
        .replaceAll("{{LOCATION_VIDEO_EMBED_URL}}", buildVideoEmbedUrl(videoUrl))
        .replaceAll("{{LOCATION_VIDEO_URL}}", videoUrl)
        .replaceAll("{{location_video_url}}", videoUrl),
  );

  const locationImages = siteData.locationdetail?.images || [];
  html = applyConditionalSection(
    html,
    "{{#haslocationimages}}",
    "{{/haslocationimages}}",
    locationImages.length > 0,
  );
  html = applyLoopSectionTracked(
    html,
    "{{#locationimages}}",
    "{{/locationimages}}",
    locationImages,
    (loopTemplate, imageId) => {
      const id = Number(imageId) || 0;
      const imageUrl = buildFileGetUrl(filesApiBaseUrl, id);
      return loopTemplate
        .replaceAll("/api/Files/Get?id={{location_image_id}}", imageUrl)
        .replaceAll("{{LOCATION_IMAGE_URL}}", imageUrl)
        .replaceAll("{{location_image_id}}", id > 0 ? imageUrl : "");
    },
  );

  if (locationImages.length > 0) {
    const imagesHtml =
      locationImages.length === 1
        ? `<div class="single-image-container"><img src="${filesApiBaseUrl}/api/Files/Get?id=${locationImages[0]}" alt="Location Image" class="single-image"></div>`
        : `<div class="image-gallery">${locationImages
            .map((id) => `<img src="${filesApiBaseUrl}/api/Files/Get?id=${id}" alt="Location Image" class="gallery-image">`)
            .join("")}</div>`;
    html = html.replace(/\{\{#if locationdetail\.images\}\}[\s\S]*?\{\{\/if\}\}/g, imagesHtml);
  } else {
    html = html.replace(/\{\{#if locationdetail\.images\}\}[\s\S]*?\{\{\/if\}\}/g, "");
  }

  const dayNames = ["", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
  const services = siteData.orgnaisatinservice || [];
  html = applyConditionalSection(html, "{{#hasservices}}", "{{/hasservices}}", services.length > 0);
  html = applyLoopSectionTracked(
    html,
    "{{#orgnaisatinservice}}",
    "{{/orgnaisatinservice}}",
    services,
    (loopTemplate, service) => {
      const serviceId = service?.id ?? 0;
      const locationId = siteData.locationdetail?.id || 0;
      const serviceBookPath = buildBookAppointmentPath(organisationId, locationId, serviceId);
      const serviceImageId = resolveServiceImageId(service);
      const serviceImageUrl = buildFileGetUrl(filesApiBaseUrl, serviceImageId);
      let serviceHtml = loopTemplate
        .replaceAll("{{Servicename}}", service?.Servicename || "")
        .replaceAll(
          "{{prize}}",
          formatInrAmount(getServiceStartingPrice(service as Parameters<typeof getServiceStartingPrice>[0]) ?? 0),
        )
        .replaceAll("{{timetaken}} mins", formatServiceDuration(service?.timetaken))
        .replaceAll("{{timetaken}} min", formatServiceDuration(service?.timetaken))
        .replaceAll("{{timetaken}}", formatServiceDuration(service?.timetaken))
        .replaceAll("{{notes}}", service?.notes || "")
        .replaceAll("{{service_id}}", String(serviceId))
        .replaceAll("{{SERVICE_BOOK_URL}}", `${getUiBaseUrl()}${serviceBookPath}`)
        .replaceAll("{{SERVICE_IMAGE_URL}}", serviceImageUrl);

      serviceHtml = applyConditionalSection(
        serviceHtml,
        "{{#service_image_id}}",
        "{{/service_image_id}}",
        serviceImageId > 0,
      );
      serviceHtml = bindFileIdToken(serviceHtml, "service_image_id", serviceImageId, serviceImageUrl);
      return serviceHtml;
    }
  );

  const timings = siteData.OrganisationServiceTiming || [];
  html = applyConditionalSection(html, "{{#hastimings}}", "{{/hastimings}}", timings.length > 0);
  html = applyLoopSectionTracked(
    html,
    "{{#OrganisationServiceTiming}}",
    "{{/OrganisationServiceTiming}}",
    timings,
    (loopTemplate, timing) =>
      loopTemplate
        .replaceAll("{{day_name}}", dayNames[timing?.day_of_week || 0] || `Day ${timing?.day_of_week || 0}`)
        .replaceAll("{{day_of_week}}", String(timing?.day_of_week ?? ""))
        .replaceAll("{{start_time}}", formatDisplayTime(timing?.start_time))
        .replaceAll("{{end_time}}", formatDisplayTime(timing?.end_time))
  );

  const events = (siteData as unknown as { events?: Array<Record<string, unknown>> })?.events || [];
  html = applyConditionalSection(html, "{{#hasevents}}", "{{/hasevents}}", events.length > 0);
  html = applyLoopSectionTracked(
    html,
    "{{#events}}",
    "{{/events}}",
    events,
    (loopTemplate, evt) => {
      const eventImageId = resolveEventImageId(evt as Record<string, unknown>);
      const eventImageUrl = buildFileGetUrl(filesApiBaseUrl, eventImageId);
      const templateWithImage = injectEventImageIfMissing(loopTemplate, eventImageUrl);

      const evtRec = evt as {
        event_name?: unknown;
        event_type?: string;
        event_date?: unknown;
        from_date?: unknown;
        to_date?: unknown;
        start_time?: string;
        end_time?: string;
        timing_config?: { StartTime?: string; EndTime?: string } | null;
        entry_amount?: unknown;
        remainingslot?: unknown;
      };
      const eventDateLabel = formatDateValue(evtRec.event_date);
      const fromDateLabel = formatDateValue(evtRec.from_date);
      const toDateLabel = formatDateValue(evtRec.to_date);
      const dateSummary =
        evtRec.event_type === "range" && fromDateLabel && toDateLabel
          ? `${fromDateLabel} – ${toDateLabel}`
          : eventDateLabel || (fromDateLabel && toDateLabel ? `${fromDateLabel} – ${toDateLabel}` : fromDateLabel);
      const startTimeLabel = formatTime12h(evtRec.start_time || evtRec.timing_config?.StartTime);
      const endTimeLabel = formatTime12h(evtRec.end_time || evtRec.timing_config?.EndTime);
      const eventTimeLabel =
        startTimeLabel && endTimeLabel
          ? `${startTimeLabel} – ${endTimeLabel}`
          : startTimeLabel || endTimeLabel;
      const eventScheduleLabel = [dateSummary, eventTimeLabel].filter(Boolean).join(" · ");
      const rawAmount = Number(evtRec.entry_amount ?? 0);
      const isFreeEvent = !Number.isFinite(rawAmount) || rawAmount <= 0;

      let eventHtml = templateWithImage
        .replaceAll("{{event_name}}", String(evtRec.event_name || ""))
        .replaceAll("{{event_date}}", eventDateLabel || dateSummary)
        .replaceAll("{{from_date}}", fromDateLabel || dateSummary)
        .replaceAll("{{to_date}}", toDateLabel)
        .replaceAll("{{start_time}}", startTimeLabel)
        .replaceAll("{{end_time}}", endTimeLabel)
        .replaceAll("{{event_time}}", eventTimeLabel)
        .replaceAll("{{event_schedule}}", eventScheduleLabel)
        .replaceAll("{{remainingslot}}", String(evtRec.remainingslot ?? ""));

      if (isFreeEvent) {
        eventHtml = eventHtml
          .replaceAll("₹{{entry_amount}}", "Free")
          .replaceAll("₹ {{entry_amount}}", "Free")
          .replaceAll("Rs. {{entry_amount}}", "Free")
          .replaceAll("Rs.{{entry_amount}}", "Free")
          .replaceAll("INR {{entry_amount}}", "Free")
          .replaceAll("{{entry_amount}}", "Free");
      } else {
        eventHtml = eventHtml.replaceAll("{{entry_amount}}", formatInrAmount(rawAmount));
      }

      const hasScheduleToken = /\{\{\s*(?:event_schedule|event_time|start_time)\s*\}\}/i.test(loopTemplate);
      const hasRenderedDate = Boolean(dateSummary) && eventHtml.includes(dateSummary);
      const hasRenderedTime = Boolean(eventTimeLabel) && eventHtml.includes(eventTimeLabel);
      const scheduleToInject =
        !hasRenderedDate && !hasRenderedTime
          ? eventScheduleLabel
          : !hasRenderedDate
            ? dateSummary
            : !hasRenderedTime
              ? eventTimeLabel
              : "";
      if ((!hasScheduleToken || !hasRenderedDate) && scheduleToInject) {
        const scheduleMarkup = `<p class="appointza-event-schedule">${scheduleToInject}</p>`;
        const injected = eventHtml.replace(/(<\/h[1-6]>)/i, `$1${scheduleMarkup}`);
        eventHtml = injected !== eventHtml ? injected : `${scheduleMarkup}${eventHtml}`;
      }

      eventHtml = eventHtml
        .replaceAll("{{description}}", String((evt as { description?: unknown }).description || ""))
        .replaceAll("{{status}}", String((evt as { status?: unknown }).status || ""))
        .replaceAll("{{EVENTBOOKURL}}", `${frontendBaseUrl}/user/events/${String((evt as { id?: unknown }).id || "")}/book`)
        .replaceAll("{{EVENT_IMAGE_URL}}", eventImageUrl);

      eventHtml = applyConditionalSection(eventHtml, "{{#event_image_id}}", "{{/event_image_id}}", eventImageId > 0);
      eventHtml = applyConditionalSection(
        eventHtml,
        "{{#to_date}}",
        "{{/to_date}}",
        !!(evt as { to_date?: unknown }).to_date
      );
      eventHtml = bindFileIdToken(eventHtml, "event_image_id", eventImageId, eventImageUrl);
      eventHtml = eventHtml.replaceAll("{{event_image_url}}", eventImageUrl);
      return eventHtml;
    }
  );

  const locationId = siteData.locationdetail?.id || 0;
  const { profile: hospitalityProfile, rooms: hospitalityRooms } = extractHospitalityFromSite(siteData);
  const policyTokens = buildHospitalityPolicyTokens(hospitalityProfile);
  const templateRooms = buildTemplateRooms(
    hospitalityRooms,
    organisationId,
    locationId,
    filesApiBaseUrl,
    fallbackImageUrl,
  );
  const templatePackages = buildTemplatePackages(
    hospitalityProfile?.packages ?? [],
    organisationId,
    locationId,
    filesApiBaseUrl,
  );
  const templateFoodMenu = buildTemplateFoodMenu(hospitalityProfile?.food_menu ?? []);
  const templateNearby = buildTemplateNearbyPlaces(hospitalityProfile?.nearby_places ?? [], filesApiBaseUrl);
  const templateGuestServices = buildTemplateGuestServices(hospitalityProfile?.guest_services ?? [], filesApiBaseUrl);

  html = replaceToken(html, "hospitality.cancellation_policy", policyTokens.cancellation_policy);
  html = replaceToken(html, "hospitality.payment_policy", policyTokens.payment_policy);
  html = replaceToken(html, "hospitality.check_in_time", policyTokens.check_in_time);
  html = replaceToken(html, "hospitality.check_out_time", policyTokens.check_out_time);
  html = replaceToken(html, "organisation.cancellation_policy", policyTokens.cancellation_policy);
  html = replaceToken(html, "organisation.payment_policy", policyTokens.payment_policy);
  html = replaceToken(html, "organisation.check_in_time", policyTokens.check_in_time);
  html = replaceToken(html, "organisation.check_out_time", policyTokens.check_out_time);

  const hasPolicies = !!(
    hospitalityProfile &&
    (policyTokens.cancellation_policy?.trim() ||
      policyTokens.payment_policy?.trim() ||
      (hospitalityProfile.checkin_time || "").trim() ||
      (hospitalityProfile.checkout_time || "").trim())
  );
  html = applyConditionalSection(html, "{{#haspolicies}}", "{{/haspolicies}}", hasPolicies);

  const hasTagline = !!(siteData.organisationdetail?.tagline || "").trim();
  const hasNotes = !!(siteData.organisationdetail?.notes || "").trim();
  html = applyConditionalSection(html, "{{#organisationtagline}}", "{{/organisationtagline}}", hasTagline);
  html = applyConditionalSection(html, "{{#organisationnotes}}", "{{/organisationnotes}}", hasNotes);

  html = applyConditionalSection(html, "{{#hasrooms}}", "{{/hasrooms}}", templateRooms.length > 0);
  html = applyConditionalSection(html, "{{#haspackages}}", "{{/haspackages}}", templatePackages.length > 0);
  html = applyConditionalSection(html, "{{#hasfoodmenu}}", "{{/hasfoodmenu}}", templateFoodMenu.length > 0);
  html = applyConditionalSection(
    html,
    "{{#hasnearby}}",
    "{{/hasnearby}}",
    templateNearby.length > 0,
  );
  html = applyConditionalSection(
    html,
    "{{#hasguestservices}}",
    "{{/hasguestservices}}",
    templateGuestServices.length > 0,
  );

  html = applyLoopSectionTracked(html, "{{#rooms}}", "{{/rooms}}", templateRooms, (loopTemplate, room) => {
    let roomHtml = prepareTemplateRoomPhotos(loopTemplate, room)
      .replaceAll("{{room.id}}", room.id)
      .replaceAll("{{room.room_number}}", room.room_number)
      .replaceAll("{{room.room_name}}", room.room_name)
      .replaceAll("{{room.name}}", room.name)
      .replaceAll("{{room.type}}", room.type)
      .replaceAll("{{room.capacity}}", String(room.capacity))
      .replaceAll("{{room.price}}", formatInrAmount(room.price))
      .replaceAll("{{room.main_photo}}", room.main_photo)
      .replaceAll("{{room.video_url}}", room.video_url)
      .replaceAll("{{room.status}}", room.status)
      .replaceAll("{{room.status_label}}", room.status_label)
      .replaceAll("{{ROOM_BOOK_URL}}", `${getUiBaseUrl()}${room.ROOM_BOOK_URL}`);

    roomHtml = applyConditionalSection(
      roomHtml,
      "{{#if_room_available}}",
      "{{/if_room_available}}",
      room.is_available,
    );
    roomHtml = applyConditionalSection(
      roomHtml,
      "{{#if_room_unavailable}}",
      "{{/if_room_unavailable}}",
      !room.is_available,
    );
    return roomHtml;
  });

  html = applyLoopSectionTracked(
    html,
    "{{#packages}}",
    "{{/packages}}",
    templatePackages,
    (loopTemplate, pkg) =>
      loopTemplate
        .replaceAll("{{package.id}}", pkg.id)
        .replaceAll("{{package.name}}", pkg.name)
        .replaceAll("₹{{package.price}}", pkg.price)
        .replaceAll("₹ {{package.price}}", pkg.price)
        .replaceAll("{{package.price}}", pkg.price)
        .replaceAll("{{package.description}}", pkg.description)
        .replaceAll("{{package.badge}}", pkg.badge)
        .replaceAll("{{package.image_url}}", pkg.image_url)
        .replaceAll("{{package.minimum_nights}}", String(pkg.minimum_nights))
        .replaceAll("{{package.max_guests}}", String(pkg.max_guests))
        .replaceAll("{{package.room_type}}", pkg.room_type)
        .replaceAll("{{package.includes}}", pkg.includes)
        .replaceAll("{{PACKAGE_BOOK_URL}}", `${getUiBaseUrl()}${pkg.PACKAGE_BOOK_URL}`),
  );

  html = applyLoopSectionTracked(
    html,
    "{{#food_menu}}",
    "{{/food_menu}}",
    templateFoodMenu,
    (loopTemplate, item) => {
      const resolvedImg =
        item.image_url?.startsWith("/") ? `${filesApiBaseUrl}${item.image_url}` : item.image_url || "";
      let foodHtml = applyConditionalSection(loopTemplate, "{{#food_image}}", "{{/food_image}}", Boolean(resolvedImg));
      foodHtml = foodHtml
        .replaceAll("{{food.meal}}", item.meal)
        .replaceAll("{{food.title}}", item.title)
        .replaceAll("{{food.description}}", item.description)
        .replaceAll("{{food.cuisines}}", item.cuisines)
        .replaceAll("{{food.image_url}}", resolvedImg);
      if (resolvedImg && !/\{\{\s*food\.image_url\s*\}\}/i.test(loopTemplate)) {
        const imgMarkup = `<div class="appointza-food-media"><img src="${resolvedImg}" alt="${item.title || item.meal}" loading="lazy" style="width:100%;height:140px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.65rem;" /></div>`;
        const injected = foodHtml.replace(/<(article|div)(\b[^>]*)>/i, `<$1$2>${imgMarkup}`);
        foodHtml = injected !== foodHtml ? injected : `${imgMarkup}${foodHtml}`;
      }
      return foodHtml;
    },
  );

  html = applyLoopSectionTracked(
    html,
    "{{#nearby_places}}",
    "{{/nearby_places}}",
    templateNearby,
    (loopTemplate, place) => {
      const resolvedImg =
        place.image_url?.startsWith("/") ? `${filesApiBaseUrl}${place.image_url}` : place.image_url || "";
      let placeHtml = applyConditionalSection(loopTemplate, "{{#place_image}}", "{{/place_image}}", Boolean(resolvedImg));
      placeHtml = placeHtml
        .replaceAll("{{place.name}}", place.name)
        .replaceAll("{{place.distance}}", place.distance)
        .replaceAll("{{place.travel_time}}", place.travel_time)
        .replaceAll("{{place.icon}}", place.icon)
        .replaceAll("{{place.image_url}}", resolvedImg)
        .replaceAll("{{place.map_url}}", place.map_url);
      if (!resolvedImg) {
        placeHtml = placeHtml
          .replace(/<div\s+class=["'][^"']*appointza-nearby-media[^"']*["'][^>]*>[\s\S]*?<\/div>/gi, "")
          .replace(/<img\b[^>]*src=["']\s*["'][^>]*>/gi, "");
      } else if (
        !/\{\{\s*place\.image_url\s*\}\}/i.test(loopTemplate) &&
        !/\{\{\s*#?\s*place_image\s*\}\}/i.test(loopTemplate)
      ) {
        const nearbyMedia = `<div class="appointza-nearby-media"><img src="${resolvedImg}" alt="${place.name}" loading="lazy" style="width:100%;height:140px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.65rem;" /></div>`;
        const napzCard = /^\s*<article\b[^>]*class\s*=\s*["'][^"']*\bnearby-card\b[^"']*["'][^>]*>\s*(?:<span\b[^>]*>[\s\S]*?<\/span>\s*)?<div\b[^>]*>/i.exec(placeHtml);
        const firstCard = napzCard ?? /<(article|div)(\b[^>]*)>/i.exec(placeHtml);
        if (firstCard) {
          const insertAt = firstCard.index + firstCard[0].length;
          placeHtml = placeHtml.slice(0, insertAt) + nearbyMedia + placeHtml.slice(insertAt);
        } else {
          placeHtml = nearbyMedia + placeHtml;
        }
      }
      if (!(place.map_url || "").trim()) {
        placeHtml = placeHtml.replace(/<a\b[^>]*>\s*View map\s*<\/a>/gi, "");
      }
      return placeHtml;
    },
  );

  html = applyLoopSectionTracked(
    html,
    "{{#guest_services}}",
    "{{/guest_services}}",
    templateGuestServices,
    (loopTemplate, guest) => {
      const resolvedImg =
        guest.image_url?.startsWith("/") ? `${filesApiBaseUrl}${guest.image_url}` : guest.image_url || "";
      const rawPrice = (guest.price || "").trim();
      const strippedCurrency = rawPrice.replace(/^(?:₹|Rs\.?|INR)\s*/i, "").trim();
      const numericPrice = strippedCurrency ? Number(strippedCurrency.replace(/,/g, "")) : NaN;
      const isPositiveNumber = Number.isFinite(numericPrice) && numericPrice > 0;
      const formattedPrice = isPositiveNumber
        ? formatPublicInrPrice(String(numericPrice))
        : strippedCurrency && strippedCurrency !== "0"
          ? strippedCurrency
          : "Complimentary";

      let guestHtml = applyConditionalSection(loopTemplate, "{{#guest_image}}", "{{/guest_image}}", Boolean(resolvedImg));
      guestHtml = applyConditionalSection(guestHtml, "{{#guest.image_url}}", "{{/guest.image_url}}", Boolean(resolvedImg));

      if (
        resolvedImg &&
        !/\{\{\s*(?:guest|guest_service)\.image_url\s*\}\}/i.test(loopTemplate)
      ) {
        const imgMarkup = `<div class="appointza-guest-service-media"><img src="${resolvedImg}" alt="${guest.name}" loading="lazy" style="width:100%;height:180px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.75rem;" onerror="var m=this.parentElement;if(m)m.style.display='none';else this.style.display='none';" /></div>`;
        const injected = guestHtml.replace(/<(article|div)(\b[^>]*)>/i, `<$1$2>${imgMarkup}`);
        guestHtml = injected !== guestHtml ? injected : `${imgMarkup}${guestHtml}`;
      }

      guestHtml = guestHtml
        .replaceAll("₹{{guest.price}}", formattedPrice)
        .replaceAll("₹ {{guest.price}}", formattedPrice)
        .replaceAll("₹{{guest_service.price}}", formattedPrice)
        .replaceAll("₹ {{guest_service.price}}", formattedPrice);

      guestHtml = guestHtml
        .replaceAll("{{guest.name}}", guest.name)
        .replaceAll("{{guest.price}}", formattedPrice)
        .replaceAll("{{guest.description}}", guest.description)
        .replaceAll("{{guest.category}}", guest.category)
        .replaceAll("{{guest.icon}}", guest.icon)
        .replaceAll("{{guest.image_url}}", resolvedImg)
        .replaceAll("{{guest_service.name}}", guest.name)
        .replaceAll("{{guest_service.price}}", formattedPrice)
        .replaceAll("{{guest_service.description}}", guest.description)
        .replaceAll("{{guest_service.category}}", guest.category)
        .replaceAll("{{guest_service.icon}}", guest.icon)
        .replaceAll("{{guest_service.image_url}}", resolvedImg);

      if (!resolvedImg) {
        guestHtml = guestHtml
          .replace(/<div\s+class=["'][^"']*appointza-guest-service-media[^"']*["'][^>]*>[\s\S]*?<\/div>/gi, "")
          .replace(/<img\b[^>]*src=["']\s*["'][^>]*>/gi, "");
      }
      return guestHtml;
    },
  );

  // Facilities (optional — may arrive as resolved display strings on site payload)
  const facilities = (
    (siteData as { facilities?: unknown }).facilities ??
    (siteData.locationdetail as { facilities?: unknown } | undefined)?.facilities ??
    []
  );
  const facilityLabels = Array.isArray(facilities)
    ? facilities
        .map((item) => {
          if (typeof item === "string") return item.trim();
          if (item && typeof item === "object" && "facility_displaytext" in item) {
            return String((item as { facility_displaytext?: unknown }).facility_displaytext || "").trim();
          }
          if (item && typeof item === "object" && "displaytext" in item) {
            return String((item as { displaytext?: unknown }).displaytext || "").trim();
          }
          return "";
        })
        .filter(Boolean)
    : [];
  html = applyConditionalSection(html, "{{#hasfacilities}}", "{{/hasfacilities}}", facilityLabels.length > 0);
  html = applyLoopSectionTracked(
    html,
    "{{#facilities}}",
    "{{/facilities}}",
    facilityLabels,
    (loopTemplate, label) => loopTemplate.replaceAll("{{facility_displaytext}}", label),
  );

  // Reviews (optional — shows when review data exists on site payload)
  const reviews = (siteData as { reviews?: Array<Record<string, unknown>> }).reviews ?? [];
  const reviewList = Array.isArray(reviews) ? reviews : [];
  html = applyConditionalSection(html, "{{#hasreviews}}", "{{/hasreviews}}", reviewList.length > 0);
  html = applyLoopSectionTracked(
    html,
    "{{#reviews}}",
    "{{/reviews}}",
    reviewList,
    (loopTemplate, review) => {
      const rating = Number(review?.rating ?? 0);
      const stars =
        String(review?.rating_stars || "").trim() ||
        (Number.isFinite(rating) && rating > 0 ? "★".repeat(Math.min(5, Math.max(0, Math.round(rating)))) : "");
      return loopTemplate
        .replaceAll("{{rating_stars}}", stars)
        .replaceAll("{{comment}}", String(review?.comment || ""));
    },
  );

  // Remove any unhandled handlebars tags to avoid showing raw placeholders to users.
  html = html.replace(/\{\{#[^}]+\}\}/g, "");
  html = html.replace(/\{\{\/[^}]+\}\}/g, "");
  html = html.replace(/\{\{[^}]+\}\}/g, "");

  // Strip AI/JSX leftovers that sometimes leak into Contact/Hours (e.g. `$135" />`, `$136" />`, stray `" "`).
  html = html.replace(/\$\d+\s*"?\s*\/>/g, "");
  html = html.replace(/\$\d+"/g, "");
  html = html.replace(/\s+"\s*"\s*/g, " ");
  html = html.replace(/<(?:MapPin|Clock|Phone|Mail|Calendar|Users)[^>]*\/?>/gi, "");
  html = html.replace(/\b(?:className|jsx)=\{[^}]*\}/gi, "");

  // Legacy templates may store absolute appointment/event URLs — keep those relative to current host.
  // Hospitality /book? stay links keep absolute main-app origin (guest checkout from subdomain).
  html = html.replace(
    /href=(["'])https?:\/\/[^"']*(\/book-appointment\/\d+\/\d+(?:\?[^"']*)?)\1/gi,
    'href=$1$2$1',
  );
  html = html.replace(
    /href=(["'])https?:\/\/[^"']*(\/user\/events\/\d+\/book)\1/gi,
    'href=$1$2$1',
  );

  html = injectTemplateNavScript(html);

  html = injectContactFormSupport(
    html,
    organisationId,
    environment.baseurl || window.location.origin,
  );

  // Normalize file/image URLs to a stable absolute HTTPS endpoint.
  html = html.replace(/https?:\/\/[^"'\s>]*\/api\/Files\/Get\?id=(\d+)/gi, (_m, id) => `${filesApiBaseUrl}/api/Files/Get?id=${id}`);
  html = html.replace(/(["'])\/api\/Files\/Get\?id=(\d+)\1/gi, (_m, quote, id) => `${quote}${filesApiBaseUrl}/api/Files/Get?id=${id}${quote}`);

  html = html.replace(/<a\b[^>]*\bhref\s*=\s*["'](?:tel|mailto):\s*["'][^>]*>[\s\S]*?<\/a>/gi, "");
  html = html.replace(/<a\b[^>]*\bhref\s*=\s*["']\s*["'][^>]*>[\s\S]*?<\/a>/gi, "");
  if (templateRooms.length > 0) {
    const stayHref = `${getUiBaseUrl()}${stayBookPath}`;
    html = html.replace(
      /<a\b([^>]*?)href\s*=\s*(["'])[^"']*\2([^>]*)>([^<]*Book a stay[^<]*)<\/a>/gi,
      `<a$1href=$2${stayHref}$2$3>$4</a>`,
    );
  }
  const bookLocationId = siteData.locationdetail?.id || 0;
  const defaultBookHref =
    (siteData.orgnaisatinservice?.length || 0) > 0 || templateRooms.length === 0
      ? `${frontendBaseUrl}${bookPath}`
      : `${getUiBaseUrl()}${stayBookPath}`;
  if (templateRooms.length > 0 && !/\/book\?roomId=/i.test(html) && !/data-appointza-rooms-fallback/i.test(html)) {
    const cards = templateRooms.slice(0, 12).map((room) => {
      const roomId = String(room.id || "");
      const name = String(room.room_name || room.name || "Room");
      const href = `${getUiBaseUrl()}/book?roomId=${encodeURIComponent(roomId)}&organisationId=${organisationId}&locationId=${bookLocationId}`;
      return `<article style="background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:1rem;"><div style="font-weight:600;">${name}</div><a href="${href}">Book Room</a></article>`;
    }).join("");
    const roomsSection = `<section id="rooms" data-appointza-rooms-fallback="1"><h2>Rooms &amp; Stays</h2><div>${cards}</div></section>`;
    html = /<\/body>/i.test(html) ? html.replace(/<\/body>/i, `${roomsSection}</body>`) : html + roomsSection;
  }
  if (templateRooms.length > 0 && /\bid\s*=\s*["']rooms["']/i.test(html) && !/href\s*=\s*["']#rooms["']/i.test(html)) {
    html = /<\/nav>/i.test(html)
      ? html.replace(/<\/nav>/i, `<a href="#rooms" class="az-nav-link">Rooms</a></nav>`)
      : html;
  }
  if (events.length > 0 && /\bid\s*=\s*["']events["']/i.test(html) && !/href\s*=\s*["']#events["']/i.test(html)) {
    html = /<\/nav>/i.test(html)
      ? html.replace(/<\/nav>/i, `<a href="#events" class="az-nav-link">Events</a></nav>`)
      : html;
  }
  html = html.replace(/href\s*=\s*(["'])#book(?:ing)?\1/gi, (match, quote) => {
    const hash = /#booking/i.test(match) ? "booking" : "book";
    if (new RegExp(`\\bid\\s*=\\s*["']${hash}["']`, "i").test(html)) return match;
    return `href=${quote}${defaultBookHref}${quote}`;
  });
  html = html.replace(
    /<a\b([^>]*?)href\s*=\s*(["'])(?:#|javascript:void\(0\);?)?\2([^>]*)>(\s*Book(?:\s+now)?\s*)<\/a>/gi,
    `<a$1href=$2${defaultBookHref}$2$3>$4</a>`,
  );
  if (/href\s*=\s*["']#events["']/i.test(html) && !/\bid\s*=\s*["']events["']/i.test(html)) {
    const fallbackId = ["services", "rooms", "packages", "nearby", "guest-services", "contact"].find((id) =>
      new RegExp(`\\bid\\s*=\\s*["']${id}["']`, "i").test(html),
    );
    if (fallbackId) {
      html = html.replace(
        new RegExp(`(<([a-z0-9]+)\\b[^>]*\\bid\\s*=\\s*["']${fallbackId}["'])`, "i"),
        `$1 id="events"`,
      );
    }
  }
  if (!(policyTokens.cancellation_policy || "").trim()) {
    html = html.replace(/<(h[1-6]|p|div|strong|span)\b[^>]*>\s*Cancellation\s*:?\s*<\/\1>\s*(?:<(p|div)\b[^>]*>\s*<\/\2>)?/gi, "");
  }
  if (!(policyTokens.payment_policy || "").trim()) {
    html = html.replace(/<(h[1-6]|p|div|strong|span)\b[^>]*>\s*Payment\s*:?\s*<\/\1>\s*(?:<(p|div)\b[^>]*>\s*<\/\2>)?/gi, "");
  }
  if (!locationPhone) {
    html = html.replace(/<(p|div|span|li|dt|dd)\b[^>]*>\s*Phone\s*:?\s*<\/\1>/gi, "");
  }
  if (!locationEmail) {
    html = html.replace(/<(p|div|span|li|dt|dd)\b[^>]*>\s*Email\s*:?\s*<\/\1>/gi, "");
  }
  html = html.replace(/\s+at\s*\./g, ".");
  html = stripEmptyDataSections(html);
  html = injectScrolledHeaderContrastFix(html);

  if (!isEditorPreview) {
    html = html.replace(/<section\b[^>]*>[\s\S]*?Customer A[\s\S]*?Customer B[\s\S]*?<\/section>/gi, "");
    html = html.replace(/(>)(\s*,\s*)+/g, "$1");
  }

  html = html.replace(
    /<img\b(?![^>]*\bonerror\s*=)([^>]*\/api\/Files\/Get\?id=\d+[^>]*)>/gi,
    '<img$1 onerror="this.style.display=\'none\'">',
  );

  // Image safety fallback: prevent broken/500 image requests from empty or unresolved ids.
  html = html.replace(/\/api\/Files\/Get\?id=\{\{[^}]+\}\}/gi, fallbackImageUrl);
  html = html.replace(/\/api\/Files\/Get\?id=(?=["'\s>])/gi, fallbackImageUrl);
  html = html.replace(/\/api\/Files\/Get\?id=0(?=["'\s>])/gi, fallbackImageUrl);
  html = html.replace(/src=(['"])\s*\/api\/Files\/Get\?id=\s*\1/gi, `src=$1${fallbackImageUrl}$1`);
  html = html.replace(/src=(['"])\s*\/api\/Files\/Get\?id=0\s*\1/gi, `src=$1${fallbackImageUrl}$1`);
  html = html.replace(/src=(['"])\s*\{\{event_image_url\}\}\s*\1/g, `src=$1${fallbackImageUrl}$1`);

  return html;
};
