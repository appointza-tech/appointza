import { describe, expect, it } from "vitest";
import { paymentLabel } from "./paymentLabel.util";

describe("paymentLabel", () => {
  it("never shows Pending for cancelled stays with balance", () => {
    expect(
      paymentLabel({ status: "cancelled", balance: 1500, total: 1500 }),
    ).toEqual({ key: "cancelled", label: "Not required" });
  });

  it("shows Paid when balance is cleared", () => {
    expect(paymentLabel({ balance: 0, total: 2000 })).toEqual({
      key: "paid",
      label: "Paid",
    });
  });

  it("shows Pay at property when flagged", () => {
    expect(paymentLabel({ payAtProperty: true, balance: 500, total: 500 })).toEqual({
      key: "pay_at_property",
      label: "Pay at property",
    });
  });

  it("shows Pending for open unpaid bookings", () => {
    expect(paymentLabel({ status: "reserved", balance: 900, total: 900 })).toEqual({
      key: "pending",
      label: "Pending",
    });
  });
});
