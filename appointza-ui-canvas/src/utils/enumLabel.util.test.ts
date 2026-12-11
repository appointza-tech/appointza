import { describe, expect, it } from "vitest";
import { enumLabel } from "@/utils/enumLabel.util";

describe("enumLabel", () => {
  it("title-cases snake_case and known codes", () => {
    expect(enumLabel("deluxe_suite")).toBe("Deluxe Suite");
    expect(enumLabel("hospitality")).toBe("Hospitality");
    expect(enumLabel("double")).toBe("Double");
    expect(enumLabel("")).toBe("—");
  });
});
