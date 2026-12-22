import { describe, expect, it } from "vitest";
import * as XLSX from "xlsx";
import {
  downloadEnquiryBulkImportTemplate,
  normalizeIndianPhone,
  parseEnquiryBulkImportFile,
  parseEnquiryBulkImportWithMapping,
  readEnquiryImportSheet,
  suggestEnquiryColumnMapping,
} from "./enquiryBulkImport.util";

function workbookBuffer(rows: unknown[][]): ArrayBuffer {
  const sheet = XLSX.utils.aoa_to_sheet(rows);
  const workbook = XLSX.utils.book_new();
  XLSX.utils.book_append_sheet(workbook, sheet, "Contacts");
  const out = XLSX.write(workbook, { type: "array", bookType: "xlsx" }) as
    | ArrayBuffer
    | Uint8Array
    | number[];
  if (out instanceof ArrayBuffer) return out;
  const bytes = out instanceof Uint8Array ? out : Uint8Array.from(out);
  return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength);
}

describe("normalizeIndianPhone", () => {
  it("strips formatting and prefixes 91 for 10-digit locals", () => {
    expect(normalizeIndianPhone("98765-43210")).toBe("919876543210");
    expect(normalizeIndianPhone("09876543210")).toBe("919876543210");
    expect(normalizeIndianPhone("+91 98765 43210")).toBe("919876543210");
    expect(normalizeIndianPhone("919876543210")).toBe("919876543210");
  });
});

describe("parseEnquiryBulkImportFile", () => {
  it("maps alias headers, normalizes phones, and flags file duplicates", () => {
    const buffer = workbookBuffer([
      ["Contact Name", "Phone", "Email ID", "Business"],
      ["Ada Lovelace", "9998887777", "ada@example.com", "Analytical Engines"],
      ["Bob", "9998887777", "bob@example.com", "Dup Co"],
      ["", "", "", ""],
      ["", "111", "", ""],
    ]);

    const parsed = parseEnquiryBulkImportFile(buffer, 42);
    expect(parsed.validItems).toHaveLength(1);
    expect(parsed.validItems[0].mobile).toBe("919998887777");
    expect(parsed.duplicateCount).toBe(1);
    expect(parsed.invalidCount).toBeGreaterThanOrEqual(2);
  });

  it("supports manual column mapping for arbitrary headers", () => {
    const buffer = workbookBuffer([
      ["Full Legal Name", "Cell", "Shop"],
      ["Priya", "9876543210", "Salon"],
    ]);
    const { headers, dataRows } = readEnquiryImportSheet(buffer);
    const mapping = suggestEnquiryColumnMapping(headers);
    // Force map if aliases miss
    mapping.name = mapping.name ?? 0;
    mapping.mobile = mapping.mobile ?? 1;
    mapping.business_name = mapping.business_name ?? 2;
    const parsed = parseEnquiryBulkImportWithMapping(dataRows, mapping, 7, headers);
    expect(parsed.validItems).toHaveLength(1);
    expect(parsed.validItems[0].name).toBe("Priya");
    expect(parsed.validItems[0].mobile).toBe("919876543210");
    expect(parsed.validItems[0].business_name).toBe("Salon");
  });

  it("requires a name column mapping", () => {
    const buffer = workbookBuffer([
      ["mobile", "email"],
      ["999", "a@b.com"],
    ]);
    expect(() => parseEnquiryBulkImportFile(buffer, 1)).toThrow(/name/i);
  });
});

describe("downloadEnquiryBulkImportTemplate", () => {
  it("is defined", () => {
    expect(typeof downloadEnquiryBulkImportTemplate).toBe("function");
  });
});
