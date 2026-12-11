/**
 * Payment chip label for bookings / stays.
 * Cancelled bookings never show "Pending".
 */
export function paymentLabel(input: {
  status?: string | null;
  paymentStatus?: string | null;
  balance?: number | null;
  total?: number | null;
  payAtProperty?: boolean;
  isPaid?: boolean | null;
}): { key: string; label: string } {
  const status = (input.status || "").toLowerCase();
  const payment = (input.paymentStatus || "").toLowerCase();

  if (
    status === "cancelled" ||
    status === "canceled" ||
    payment === "cancelled" ||
    payment === "canceled" ||
    payment === "not_required"
  ) {
    return { key: "cancelled", label: "Not required" };
  }

  if (input.payAtProperty) {
    return { key: "pay_at_property", label: "Pay at property" };
  }

  if (payment === "paid" || input.isPaid === true) {
    return { key: "paid", label: "Paid" };
  }
  if (payment === "failed") {
    return { key: "failed", label: "Failed" };
  }
  if (payment === "refunded") {
    return { key: "refunded", label: "Refunded" };
  }

  const balance = Number(input.balance ?? 0);
  const total = Number(input.total ?? 0);
  if (total > 0 && balance <= 0) {
    return { key: "paid", label: "Paid" };
  }
  if (balance > 0 || payment === "pending" || payment === "") {
    return { key: "pending", label: "Pending" };
  }

  return { key: "pending", label: "Pending" };
}
