import { useEffect, useMemo, useState } from "react";
import { Loader2 } from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import type { OrganisationRoom } from "@/models/hospitality.model";
import { hospitalityService } from "@/services/hospitality.service";
import {
  GuestHospitalityBookingService,
  type HospitalityBookingQuote,
} from "@/services/guestHospitalityBooking.service";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";
import { formatRoomPricingRateSummary } from "@/utils/roomBooking.util";

type AdminNewStayDialogProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  organisationId: number;
  organisationLocationId: number;
  rooms: OrganisationRoom[];
  defaultDateIso: string;
  onCreated: () => Promise<unknown>;
};

function addDaysIso(isoDate: string, days: number): string {
  const d = new Date(`${isoDate.slice(0, 10)}T12:00:00`);
  if (Number.isNaN(d.getTime())) return isoDate;
  d.setDate(d.getDate() + days);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

export function AdminNewStayDialog({
  open,
  onOpenChange,
  organisationId,
  organisationLocationId,
  rooms,
  defaultDateIso,
  onCreated,
}: AdminNewStayDialogProps) {
  const { toast } = useToast();
  const bookingQuoteService = useMemo(() => new GuestHospitalityBookingService(), []);
  const bookableRooms = useMemo(
    () =>
      rooms.filter(
        (r) =>
          r.isactive !== false &&
          !["maintenance", "blocked"].includes((r.status || "").toLowerCase()),
      ),
    [rooms],
  );

  const [roomId, setRoomId] = useState<number>(0);
  const [checkIn, setCheckIn] = useState(defaultDateIso);
  const [checkOut, setCheckOut] = useState(addDaysIso(defaultDateIso, 1));
  const [persons, setPersons] = useState(1);
  const [guestName, setGuestName] = useState("");
  const [guestPhone, setGuestPhone] = useState("");
  const [guestEmail, setGuestEmail] = useState("");
  const [paymentStatus, setPaymentStatus] = useState<"unpaid" | "paid">("unpaid");
  const [paymentMethod, setPaymentMethod] = useState("Cash");
  const [notes, setNotes] = useState("");
  const [quote, setQuote] = useState<HospitalityBookingQuote | null>(null);
  const [quoteKey, setQuoteKey] = useState("");
  const [quoteLoading, setQuoteLoading] = useState(false);
  const [quoteError, setQuoteError] = useState("");
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    if (!open) return;
    setCheckIn(defaultDateIso);
    setCheckOut(addDaysIso(defaultDateIso, 1));
    setRoomId((prev) =>
      prev > 0 && bookableRooms.some((r) => r.id === prev)
        ? prev
        : bookableRooms[0]?.id ?? 0,
    );
    setPersons(1);
    setGuestName("");
    setGuestPhone("");
    setGuestEmail("");
    setPaymentStatus("unpaid");
    setPaymentMethod("Cash");
    setNotes("");
    setQuote(null);
    setQuoteKey("");
    setQuoteLoading(false);
    setQuoteError("");
  }, [open, defaultDateIso, bookableRooms]);

  const digits = guestPhone.replace(/\D/g, "");
  const currentQuoteKey = `${organisationId}:${organisationLocationId}:${roomId}:${checkIn}:${checkOut}:${persons}`;
  const quoteIsCurrent = Boolean(quote && quoteKey === currentQuoteKey);
  const canCreate =
    roomId > 0 &&
    Boolean(guestName.trim()) &&
    digits.length >= 10 &&
    Boolean(checkIn && checkOut && checkOut > checkIn) &&
    quoteIsCurrent &&
    !quoteLoading &&
    !quoteError &&
    !submitting;

  useEffect(() => {
    if (!open || !organisationId || !organisationLocationId || roomId <= 0 || !checkIn || !checkOut) {
      setQuote(null);
      setQuoteKey("");
      setQuoteLoading(false);
      setQuoteError("");
      return;
    }
    if (checkOut <= checkIn) {
      setQuote(null);
      setQuoteKey("");
      setQuoteLoading(false);
      setQuoteError("Check-out must be after check-in.");
      return;
    }
    let cancelled = false;
    const requestKey = `${organisationId}:${organisationLocationId}:${roomId}:${checkIn}:${checkOut}:${persons}`;
    setQuote(null);
    setQuoteKey("");
    setQuoteLoading(true);
    setQuoteError("");
    (async () => {
      try {
        const res = await bookingQuoteService.quote({
          organisationId,
          organisationLocationId,
          checkIn,
          checkOut,
          roomId: String(roomId),
          persons: Math.max(1, persons),
          extraBeds: 0,
        });
        if (!cancelled) {
          setQuote(res);
          setQuoteKey(requestKey);
          setQuoteError("");
        }
      } catch (err) {
        if (!cancelled) {
          setQuote(null);
          setQuoteKey("");
          setQuoteError(err instanceof Error ? err.message : "Could not calculate stay total.");
        }
      } finally {
        if (!cancelled) setQuoteLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, organisationId, organisationLocationId, roomId, checkIn, checkOut, persons, bookingQuoteService]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting) return;
    if (!quoteIsCurrent || quoteLoading || !quote || quoteError) return;
    if (roomId <= 0) {
      toast({ title: "Select a room", variant: "destructive" });
      return;
    }
    if (!guestName.trim()) {
      toast({ title: "Guest name is required", variant: "destructive" });
      return;
    }
    if (digits.length < 10) {
      toast({ title: "Enter a valid 10-digit phone number", variant: "destructive" });
      return;
    }
    if (!checkIn || !checkOut || checkOut <= checkIn) {
      toast({ title: "Check-out date must be after check-in", variant: "destructive" });
      return;
    }

    setSubmitting(true);
    try {
      const stay = await hospitalityService.adminCreateStay({
        organisation_id: organisationId,
        organisation_location_id: organisationLocationId,
        room_id: roomId,
        check_in: checkIn,
        check_out: checkOut,
        persons: Math.max(1, persons),
        guest_name: guestName.trim(),
        guest_phone: guestPhone.trim(),
        guest_email: guestEmail.trim() || undefined,
        payment_status: paymentStatus,
        payment_method: paymentStatus === "paid" ? paymentMethod : "",
        paid_amount: paymentStatus === "paid" ? quote?.total : 0,
        notes: notes.trim(),
      });
      toast({
        title: "Stay created",
        description: stay.booking_id
          ? `Booking ${stay.booking_id} reserved cleanly.`
          : "Room stay booked cleanly.",
      });
      onOpenChange(false);
      await onCreated();
    } catch (err) {
      toast({
        title: "Could not create stay",
        description: err instanceof Error ? err.message : "Failed to save stay.",
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(next) => !submitting && onOpenChange(next)}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>New room stay</DialogTitle>
          <DialogDescription>
            Book a stay directly from admin (uses live dates &amp; rates without sending OTP).
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={handleSubmit} className="space-y-3 text-sm">
          <div className="space-y-1">
            <Label>Room *</Label>
            <select
              className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
              value={roomId}
              onChange={(e) => setRoomId(Number(e.target.value) || 0)}
            >
              {bookableRooms.map((r) => (
                <option key={r.id} value={r.id}>
                  Room {r.room_number} {r.room_name ? `— ${r.room_name}` : ""} (
                  {formatRoomPricingRateSummary(r.pricing) || `₹${r.pricing.price_per_night}/night`})
                </option>
              ))}
            </select>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Check-in *</Label>
              <Input
                type="date"
                value={checkIn}
                onChange={(e) => setCheckIn(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1">
              <Label>Check-out *</Label>
              <Input
                type="date"
                value={checkOut}
                onChange={(e) => setCheckOut(e.target.value)}
                required
              />
            </div>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Guest phone *</Label>
              <Input
                value={guestPhone}
                onChange={(e) => setGuestPhone(e.target.value)}
                placeholder="10-digit mobile"
                required
              />
            </div>
            <div className="space-y-1">
              <Label>Guest name *</Label>
              <Input
                value={guestName}
                onChange={(e) => setGuestName(e.target.value)}
                placeholder="Full name"
                required
              />
            </div>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Guests</Label>
              <Input
                type="number"
                min={1}
                value={persons}
                onChange={(e) => setPersons(Math.max(1, Number(e.target.value) || 1))}
              />
            </div>
            <div className="space-y-1">
              <Label>Guest email (optional)</Label>
              <Input
                type="email"
                value={guestEmail}
                onChange={(e) => setGuestEmail(e.target.value)}
                placeholder="guest@example.com"
              />
            </div>
          </div>

          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Payment status</Label>
              <select
                className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                value={paymentStatus}
                onChange={(e) => setPaymentStatus(e.target.value === "paid" ? "paid" : "unpaid")}
              >
                <option value="unpaid">Unpaid (Pay at property)</option>
                <option value="paid">Paid</option>
              </select>
            </div>
            {paymentStatus === "paid" ? (
              <div className="space-y-1">
                <Label>Payment method</Label>
                <select
                  className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                  value={paymentMethod}
                  onChange={(e) => setPaymentMethod(e.target.value)}
                >
                  <option value="Cash">Cash</option>
                  <option value="UPI">UPI</option>
                  <option value="Card">Card</option>
                </select>
              </div>
            ) : null}
          </div>

          <div className="space-y-1">
            <Label>Notes (optional)</Label>
            <Textarea
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder="Special requests, ID note, etc."
              rows={2}
            />
          </div>

          {quoteError ? (
            <p role="alert" className="text-xs text-red-600">{quoteError}</p>
          ) : quoteLoading ? (
            <p role="status" className="text-xs text-stone-500">Calculating stay total…</p>
          ) : quoteIsCurrent && quote ? (
            <div className="rounded-lg border border-stone-200 bg-stone-50 px-3 py-2 text-xs text-stone-700">
              <div className="flex justify-between font-medium text-stone-900">
                <span>Estimated total ({quote.duration_label})</span>
                <span>{formatAppointzaInr(quote.total)}</span>
              </div>
              {(quote.weekend_nights ?? 0) > 0 ? (
                <p className="mt-0.5 text-stone-500">
                  Includes {quote.weekend_nights} weekend night(s)
                  {quote.weekend_rate_fallback ? " (weekday rate fallback)" : ""}
                </p>
              ) : null}
            </div>
          ) : null}

          <DialogFooter className="pt-2">
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)} disabled={submitting}>
              Cancel
            </Button>
            <Button type="submit" disabled={!canCreate || bookableRooms.length === 0}>
              {submitting ? (
                <>
                  <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                  Creating…
                </>
              ) : (
                "Create stay"
              )}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
