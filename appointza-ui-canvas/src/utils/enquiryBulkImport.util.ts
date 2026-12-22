import * as XLSX from "xlsx";
import type { Enquiry } from "@/models/enquiry.model";
import { emptyEnquiry } from "@/models/enquiry.model";

export const ENQUIRY_BULK_IMPORT_FIELDS = [
  { key: "name", label: "Name", required: true },
  { key: "owner_name", label: "Owner Name", required: false },
  { key: "business_name", label: "Business Name", required: false },
  { key: "mobile", label: "Mobile Number", required: false },
  { key: "email", label: "Email", required: false },
  { key: "category", label: "Category", required: false },
  { key: "website", label: "Website", required: false },
  { key: "google_maps_link", label: "Google Maps Link", required: false },
  { key: "address", label: "Address", required: false },
  { key: "pin_code", label: "PIN Code", required: false },
  { key: "area", label: "Area", required: false },
  { key: "city", label: "City", required: false },
  { key: "state", label: "State", required: false },
  { key: "lead_type", label: "Type", required: false },
  { key: "source", label: "Lead Source", required: false },
  { key: "tags", label: "Tags", required: false },
  { key: "notes", label: "Notes", required: false },
] as const;

export type EnquiryBulkImportHeader = (typeof ENQUIRY_BULK_IMPORT_FIELDS)[number]["key"];

/** @deprecated Prefer ENQUIRY_BULK_IMPORT_FIELDS */
export const ENQUIRY_BULK_IMPORT_HEADERS = ENQUIRY_BULK_IMPORT_FIELDS.map((f) => f.key);

export type EnquiryBulkDuplicateMode = "skip" | "update";

export type EnquiryBulkParseRow = {
  row: number;
  item: Enquiry;
  errors: string[];
  duplicate?: boolean;
};

export type EnquiryBulkParseResult = {
  rows: EnquiryBulkParseRow[];
  validItems: Enquiry[];
  invalidCount: number;
  duplicateCount: number;
  sourceHeaders: string[];
};

export type EnquiryBulkColumnMapping = Partial<Record<EnquiryBulkImportHeader, number | null>>;

const HEADER_ALIASES: Record<string, EnquiryBulkImportHeader> = {
  name: "name",
  contact_name: "name",
  full_name: "name",
  full_legal_name: "name",
  contact: "name",
  lead_name: "name",
  cell: "mobile",
  shop: "business_name",
  mobile: "mobile",
  phone: "mobile",
  phone_number: "mobile",
  mobilenumber: "mobile",
  mobile_number: "mobile",
  whatsapp: "mobile",
  email: "email",
  email_id: "email",
  emailid: "email",
  business_name: "business_name",
  business: "business_name",
  company: "business_name",
  company_name: "business_name",
  owner_name: "owner_name",
  owner: "owner_name",
  category: "category",
  website: "website",
  url: "website",
  google_maps_link: "google_maps_link",
  maps_link: "google_maps_link",
  google_maps: "google_maps_link",
  address: "address",
  pin_code: "pin_code",
  pincode: "pin_code",
  zip: "pin_code",
  zipcode: "pin_code",
  area: "area",
  city: "city",
  state: "state",
  lead_type: "lead_type",
  type: "lead_type",
  source: "source",
  lead_source: "source",
  tags: "tags",
  notes: "notes",
  message: "notes",
  remark: "notes",
  remarks: "notes",
};

export function normalizeHeader(value: unknown): string {
  return String(value ?? "")
    .trim()
    .toLowerCase()
    .replace(/[\s\-]+/g, "_")
    .replace(/[^\w]/g, "");
}

export function cellText(value: unknown): string {
  if (value == null) return "";
  if (typeof value === "number" && Number.isFinite(value)) {
    return String(value);
  }
  return String(value).trim();
}

/** Normalize Indian mobiles: digits only, ensure 91 country code for 10-digit locals. */
export function normalizeIndianPhone(raw: string): string {
  let digits = String(raw || "").replace(/\D/g, "");
  if (!digits) return "";
  while (digits.startsWith("0") && digits.length > 10) {
    digits = digits.replace(/^0+/, "");
  }
  if (digits.length === 10) {
    digits = `91${digits}`;
  } else if (digits.length === 11 && digits.startsWith("0")) {
    digits = `91${digits.slice(1)}`;
  } else if (digits.length === 12 && digits.startsWith("91")) {
    // already normalized
  } else if (digits.length === 13 && digits.startsWith("910")) {
    digits = `91${digits.slice(3)}`;
  }
  return digits;
}

export function suggestEnquiryColumnMapping(headers: string[]): EnquiryBulkColumnMapping {
  const map: EnquiryBulkColumnMapping = {};
  headers.forEach((header, index) => {
    const alias = HEADER_ALIASES[normalizeHeader(header)];
    if (alias && map[alias] == null) {
      map[alias] = index;
    }
  });
  return map;
}

export function readEnquiryImportSheet(fileBuffer: ArrayBuffer): {
  headers: string[];
  dataRows: unknown[][];
} {
  const workbook = XLSX.read(fileBuffer, { type: "array", cellDates: false });
  const sheetName = workbook.SheetNames[0];
  if (!sheetName) return { headers: [], dataRows: [] };
  const sheet = workbook.Sheets[sheetName];
  const matrix = XLSX.utils.sheet_to_json(sheet, {
    header: 1,
    defval: "",
    raw: false,
  }) as unknown[][];
  if (matrix.length === 0) return { headers: [], dataRows: [] };
  const headers = (matrix[0] || []).map((h) => cellText(h) || "");
  return { headers, dataRows: matrix.slice(1) };
}

function buildItemFromMappedRow(
  line: unknown[],
  mapping: EnquiryBulkColumnMapping,
  organisationId: number,
): Enquiry {
  const get = (key: EnquiryBulkImportHeader) => {
    const idx = mapping[key];
    if (idx == null || idx < 0) return "";
    return cellText(line[idx]);
  };

  const name = get("name");
  const mobileRaw = get("mobile");
  const mobile = normalizeIndianPhone(mobileRaw) || mobileRaw.trim();
  const email = get("email");
  const business_name = get("business_name");
  const owner_name = get("owner_name");
  const category = get("category");
  const website = get("website");
  const google_maps_link = get("google_maps_link");
  const address = get("address");
  const pin_code = get("pin_code");
  const area = get("area");
  const city = get("city");
  const state = get("state");
  const lead_type = get("lead_type");
  const source = get("source");
  const tags = get("tags");
  const notes = get("notes");

  const item = emptyEnquiry(organisationId);
  item.name = name;
  item.mobile = mobile;
  item.email = email;
  item.business_name = business_name;
  item.owner_name = owner_name;
  item.category = category;
  item.website = website;
  item.google_maps_link = google_maps_link;
  item.address = address;
  item.pin_code = pin_code;
  item.area = area;
  item.city = city;
  item.state = state;
  item.lead_type = lead_type;
  item.source = source || "Bulk Import";
  item.tags = tags;
  item.notes = notes;
  item.status = "new";
  item.message = [
    business_name && `Business: ${business_name}`,
    owner_name && `Owner: ${owner_name}`,
    address && `Address: ${address}`,
  ]
    .filter(Boolean)
    .join(" · ");
  return item;
}

function isBlankItem(item: Enquiry): boolean {
  return !(
    item.name ||
    item.mobile ||
    item.email ||
    item.business_name ||
    item.owner_name ||
    item.category ||
    item.website ||
    item.google_maps_link ||
    item.address ||
    item.pin_code ||
    item.area ||
    item.city ||
    item.state ||
    item.lead_type ||
    item.source ||
    item.tags ||
    item.notes
  );
}

export function parseEnquiryBulkImportWithMapping(
  dataRows: unknown[][],
  mapping: EnquiryBulkColumnMapping,
  organisationId: number,
  sourceHeaders: string[] = [],
): EnquiryBulkParseResult {
  if (mapping.name == null) {
    throw new Error('Map a spreadsheet column to "Name" before importing.');
  }

  const rows: EnquiryBulkParseRow[] = [];
  const validItems: Enquiry[] = [];
  let invalidCount = 0;
  let duplicateCount = 0;
  const seenPhones = new Set<string>();

  dataRows.forEach((line, i) => {
    const item = buildItemFromMappedRow(line || [], mapping, organisationId);
    if (isBlankItem(item)) return;

    const errors: string[] = [];
    if (!item.name.trim()) errors.push("Name is required");
    if (item.mobile) {
      const normalized = normalizeIndianPhone(item.mobile);
      if (!normalized || normalized.length < 12) {
        errors.push("Mobile number looks invalid");
      } else {
        item.mobile = normalized;
        if (seenPhones.has(normalized)) {
          errors.push("Duplicate phone in file");
          duplicateCount += 1;
        } else {
          seenPhones.add(normalized);
        }
      }
    }

    const parsed: EnquiryBulkParseRow = {
      row: i + 2,
      item,
      errors,
      duplicate: errors.includes("Duplicate phone in file"),
    };
    rows.push(parsed);
    if (errors.length > 0) {
      invalidCount += 1;
    } else {
      validItems.push(item);
    }
  });

  return { rows, validItems, invalidCount, duplicateCount, sourceHeaders };
}

/** Auto-map headers then parse (backward compatible). */
export function parseEnquiryBulkImportFile(
  fileBuffer: ArrayBuffer,
  organisationId: number,
): EnquiryBulkParseResult {
  const { headers, dataRows } = readEnquiryImportSheet(fileBuffer);
  if (headers.length === 0 || dataRows.length === 0) {
    return { rows: [], validItems: [], invalidCount: 0, duplicateCount: 0, sourceHeaders: headers };
  }
  const mapping = suggestEnquiryColumnMapping(headers);
  if (mapping.name == null) {
    throw new Error('Excel must include a "name" column (or Contact Name / Full Name), or map columns manually.');
  }
  return parseEnquiryBulkImportWithMapping(dataRows, mapping, organisationId, headers);
}

export function downloadEnquiryBulkImportTemplate() {
  const headers = ENQUIRY_BULK_IMPORT_FIELDS.map((f) => f.key);
  const sample = [
    headers,
    [
      "Priya Sharma",
      "Priya Sharma",
      "Sharma Salon",
      "9876543210",
      "priya@example.com",
      "Beauty",
      "https://example.com",
      "",
      "12 MG Road",
      "560001",
      "Ashok Nagar",
      "Bengaluru",
      "Karnataka",
      "Hot lead",
      "Bulk Import",
      "vip, salon",
      "Interested in monthly plan",
    ],
  ];
  const sheet = XLSX.utils.aoa_to_sheet(sample);
  const workbook = XLSX.utils.book_new();
  XLSX.utils.book_append_sheet(workbook, sheet, "Contacts");
  XLSX.writeFile(workbook, "appointza-contacts-import-template.xlsx");
}
