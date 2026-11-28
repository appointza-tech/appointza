import { useEffect, useState } from "react";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import type { OrganisationRoom, OrganisationRoomStatusEvent } from "@/models/hospitality.model";
import {
  ROOM_STATUSES,
  ROOM_STATUS_FUNNEL,
  roomStatusEventLabel,
  statusClassName,
  statusLabel,
} from "@/models/hospitality.model";
import { formatRoomTypeLabel } from "@/utils/roomAmenities.util";
import {
  canCancelStay,
  canCheckInStay,
  resolveRoomBookingId,
  resolveRoomStay,
  roomBookingLabel,
  roomBookingReference,
  roomGuestName,
  roomGuestPhone,
  roomIsPaid,
  roomPaymentSummary,
} from "@/utils/roomBooking.util";
import { hospitalityService } from "@/services/hospitality.service";
import { useIsMobile } from "@/hooks/use-mobile";
import { formatAppointzaDate, formatRoomStayStatus } from "@/utils/appointzaFormatters";
import { cn } from "@/lib/utils";
import { Loader2 } from "lucide-react";

type RoomBookingDetailsDialogProps = {
  room: OrganisationRoom | null;
  open: boolean;
  onClose: () => void;
  busy?: boolean;
  onStatusChange?: (room: OrganisationRoom, status: string) => void;
  onCheckout?: (room: OrganisationRoom) => void;
  onMarkClean?: (room: OrganisationRoom) => void;
  onStayAction?: (
    room: OrganisationRoom,
    action: string,
    extra?: { cancel_reason?: string; check_in?: string; check_out?: string; guest_name?: string; guest_phone?: string; persons?: number },
  ) => void;
};

function formatInr(amount: number) {
  return `₹${amount.toLocaleString("en-IN", { minimumFractionDigits: 0, maximumFractionDigits: 2 })}`;
}

function formatEventTime(value?: string) {
  if (!value) return "—";
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return value;
  return d.toLocaleString("en-IN", {
    timeZone: "Asia/Kolkata",
    day: "numeric",
    month: "short",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  });
}

export default function RoomBookingDetailsDialog({
  room,
  open,
  onClose,
  busy = false,
  onStatusChange,
  onCheckout,
  onMarkClean,
  onStayAction,
}: RoomBookingDetailsDialogProps) {
  const isMobile = useIsMobile();
  const [events, setEvents] = useState<OrganisationRoomStatusEvent[]>([]);
  const [loadingEvents, setLoadingEvents] = useState(false);
  const [cancelReason, setCancelReason] = useState("");
  const [editCheckIn, setEditCheckIn] = useState("");
  const [editCheckOut, setEditCheckOut] = useState("");
  const [editGuestName, setEditGuestName] = useState("");
  const [editGuestPhone, setEditGuestPhone] = useState("");

  const activeStay = resolveRoomStay(room);
  const effectiveBookingId = resolveRoomBookingId(room);
  const effectiveGuest =
    room?.guest?.name?.trim() || room?.guest?.phone?.trim()
      ? room.guest
      : activeStay?.guest ?? room?.guest ?? null;
  const effectivePayment =
    (room?.payment?.total ?? 0) > 0 ? room?.payment : activeStay?.payment ?? room?.payment ?? null;
  const effectiveCheckIn = room?.booking?.check_in || activeStay?.check_in || "";
  const effectiveCheckOut = room?.booking?.check_out || activeStay?.check_out || "";
  const effectiveNights = room?.booking?.nights || activeStay?.nights || 0;
  const displayRoom: OrganisationRoom | null = room
    ? {
        ...room,
        guest: effectiveGuest,
        payment: effectivePayment,
        booking: {
          booking_id: effectiveBookingId,
          check_in: effectiveCheckIn,
          check_out: effectiveCheckOut,
          nights: effectiveNights,
          stays: room.booking?.stays ?? [],
        },
      }
    : null;

  useEffect(() => {
    if (!open || !room) return;
    setEditCheckIn(effectiveCheckIn);
    setEditCheckOut(effectiveCheckOut);
    setEditGuestName(effectiveGuest?.name || "");
    setEditGuestPhone(effectiveGuest?.phone || "");
    setCancelReason("");
  }, [open, room?.id, effectiveBookingId, effectiveCheckIn, effectiveCheckOut, effectiveGuest?.name, effectiveGuest?.phone]);

  useEffect(() => {
    if (!open || !room?.id || !room.organisation_id) {
      setEvents([]);
      return;
    }

    let cancelled = false;
    (async () => {
      setLoadingEvents(true);
      try {
        const items = await hospitalityService.selectRoomStatusEvents({
          organisation_id: room.organisation_id,
          organisation_room_id: room.id,
          booking_id: effectiveBookingId,
          limit: 50,
        });
        if (!cancelled) setEvents(items || []);
      } catch {
        if (!cancelled) setEvents([]);
      } finally {
        if (!cancelled) setLoadingEvents(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [open, room?.id, room?.organisation_id, room?.status, effectiveBookingId, busy]);

  if (!room || !displayRoom) return null;

  const stayStatus = (activeStay?.status || room.status || "").trim().toLowerCase();
  const dNow = new Date();
  const todayIso = `${dNow.getFullYear()}-${String(dNow.getMonth() + 1).padStart(2, "0")}-${String(dNow.getDate()).padStart(2, "0")}`;
  const isEarlyCheckIn = Boolean(effectiveCheckIn && todayIso < effectiveCheckIn.slice(0, 10));
  const checkInDateDisplay = effectiveCheckIn
    ? new Date(`${effectiveCheckIn.slice(0, 10)}T12:00:00`).toLocaleDateString("en-IN", {
        day: "numeric",
        month: "short",
        year: "numeric",
      })
    : "";
  const earlyCheckInTooltip = checkInDateDisplay
    ? `Check-in opens on ${checkInDateDisplay}`
    : undefined;
  const allowCheckIn = canCheckInStay(
    activeStay ?? { check_in: effectiveCheckIn, check_out: effectiveCheckOut, closed: false, status: stayStatus },
    todayIso,
  );
  const allowConfirm = !activeStay?.closed && stayStatus !== "confirmed" && stayStatus !== "checked_in";
  const allowCheckOut = stayStatus === "checked_in" || (room.status || "").toLowerCase() === "occupied" || (room.status || "").toLowerCase() === "checkout_pending";
  const allowNoShow = !activeStay?.closed && stayStatus !== "checked_in";
  const isCheckedOutStay = stayStatus === "checked_out" || (Boolean(activeStay?.closed) && stayStatus !== "cancelled" && stayStatus !== "no_show");
  const isCheckedInStay = stayStatus === "checked_in";
  const allowCancel = canCancelStay(activeStay ?? { closed: false, status: stayStatus });
  const requiresCancelReason = isCheckedInStay && !cancelReason.trim();
  const allowEdit = !activeStay?.closed && stayStatus !== "checked_out" && stayStatus !== "cancelled" && stayStatus !== "no_show";

  const paid = roomIsPaid(displayRoom);
  const total = effectivePayment?.total ?? 0;
  const amountPaid = effectivePayment?.paid ?? 0;
  const balance = effectivePayment?.balance ?? Math.max(0, total - amountPaid);
  const canManage = Boolean(onStatusChange || onCheckout || onMarkClean);

  const chronological = [...events].sort(
    (a, b) => new Date(a.occurred_at).getTime() - new Date(b.occurred_at).getTime(),
  );

  const latestByFunnelType = new Map<string, OrganisationRoomStatusEvent>();
  for (const ev of chronological) {
    const key = (ev.event_type || "").toLowerCase();
    const src = (ev.source || "").toLowerCase();
    if (ROOM_STATUS_FUNNEL.some((s) => s.event_type === key)) {
      latestByFunnelType.set(key, ev);
    }
    // Treat "booked" and reserved status as same funnel step
    if (key === "booked" || ev.to_status === "reserved") {
      latestByFunnelType.set("booked", ev);
    }
    if (key === "checkin" || src === "check_in" || src === "checkin" || ev.to_status === "occupied") {
      latestByFunnelType.set("checkin", ev);
    }
    if (key === "checkout" || src === "check_out" || src === "checkout" || ev.to_status === "checkout_pending") {
      latestByFunnelType.set("checkout", ev);
    }
    if (key === "available" && src === "mark_clean") {
      latestByFunnelType.set("clean", ev);
    }
  }

  return (
    <Sheet open={open} onOpenChange={(next) => !next && onClose()}>
      <SheetContent
        side={isMobile ? "bottom" : "right"}
        className={cn(
          "overflow-y-auto",
          isMobile
            ? "h-[88dvh] max-h-[88dvh] rounded-t-3xl p-4"
            : "h-dvh w-full p-6 sm:max-w-lg",
        )}
      >
        <SheetHeader>
          <SheetTitle>Room booking details</SheetTitle>
          <SheetDescription>{roomBookingLabel(room)}</SheetDescription>
        </SheetHeader>

        <div className="space-y-5 text-sm">
          <div className="flex flex-wrap items-center gap-2">
            <Badge className={statusClassName(room.status)}>{statusLabel(room.status)}</Badge>
            <Badge variant="outline">
              {activeStay?.status ? `Stay: ${formatRoomStayStatus(activeStay.status, activeStay.closed)}` : "Room stay"}
            </Badge>
            {effectiveBookingId ? (
              <Badge variant="secondary">Ref {roomBookingReference(displayRoom)}</Badge>
            ) : null}
          </div>

          <section className="space-y-3">
            <h3 className="font-semibold text-appointza-navy">Stay funnel</h3>
            {loadingEvents ? (
              <div className="flex items-center gap-2 text-stone-500">
                <Loader2 className="h-4 w-4 animate-spin" />
                Loading timeline…
              </div>
            ) : (
              <ol className="space-y-2">
                {ROOM_STATUS_FUNNEL.map((step) => {
                  const hit = latestByFunnelType.get(step.event_type);
                  const done = Boolean(hit);
                  return (
                    <li
                      key={step.event_type}
                      className={cn(
                        "rounded-xl border px-3 py-2.5",
                        done
                          ? "border-emerald-200 bg-emerald-50/70"
                          : "border-stone-100 bg-stone-50/80",
                      )}
                    >
                      <div className="flex items-start justify-between gap-2">
                        <div>
                          <p
                            className={cn(
                              "text-sm font-medium",
                              done ? "text-appointza-navy" : "text-stone-500",
                            )}
                          >
                            {step.label}
                          </p>
                          {hit ? (
                            <p className="mt-0.5 text-xs text-stone-600">
                              {formatEventTime(hit.occurred_at)}
                              {hit.changed_by_name
                                ? ` · ${hit.changed_by_name}`
                                : ""}
                            </p>
                          ) : (
                            <p className="mt-0.5 text-xs text-stone-400">Not yet</p>
                          )}
                        </div>
                        <Badge
                          variant="outline"
                          className={cn(
                            "shrink-0 text-[10px]",
                            done ? "border-emerald-300 text-emerald-800" : "text-stone-400",
                          )}
                        >
                          {done ? "Done" : "Pending"}
                        </Badge>
                      </div>
                    </li>
                  );
                })}
              </ol>
            )}
          </section>

          <section className="space-y-2">
            <h3 className="font-semibold text-appointza-navy">Full timeline</h3>
            {loadingEvents ? null : chronological.length === 0 ? (
              <p className="rounded-xl border border-dashed border-stone-200 px-3 py-4 text-center text-xs text-stone-500">
                No status changes recorded yet. Changing status (Reserved, Check-in, Checkout,
                Clean) will store the time here.
              </p>
            ) : (
              <ul className="space-y-2">
                {[...chronological].reverse().map((ev) => (
                  <li
                    key={ev.id}
                    className="rounded-xl border border-stone-100 bg-white px-3 py-2.5"
                  >
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge className={statusClassName(ev.to_status)}>
                        {roomStatusEventLabel(ev.event_type, ev.to_status)}
                      </Badge>
                      {ev.from_status ? (
                        <span className="text-xs text-stone-400">
                          from {statusLabel(ev.from_status)}
                        </span>
                      ) : null}
                    </div>
                    <p className="mt-1 text-xs text-stone-600">
                      {formatEventTime(ev.occurred_at)}
                      {ev.changed_by_name ? ` · ${ev.changed_by_name}` : ""}
                    </p>
                    {ev.notes?.trim() ? (
                      <p className="mt-1 text-xs text-stone-500">{ev.notes}</p>
                    ) : null}
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className="space-y-2">
            <h3 className="font-semibold text-appointza-navy">Guest</h3>
            <dl className="grid gap-1.5 sm:grid-cols-2">
              <div>
                <dt className="text-stone-500">Name</dt>
                <dd className="font-medium">{roomGuestName(displayRoom)}</dd>
              </div>
              <div>
                <dt className="text-stone-500">Phone</dt>
                <dd>{roomGuestPhone(displayRoom)}</dd>
              </div>
              {effectiveGuest?.email?.trim() ? (
                <div className="sm:col-span-2">
                  <dt className="text-stone-500">Email</dt>
                  <dd>{effectiveGuest.email}</dd>
                </div>
              ) : null}
            </dl>
          </section>

          <section className="space-y-2">
            <h3 className="font-semibold text-appointza-navy">Room</h3>
            <dl className="grid gap-1.5 sm:grid-cols-2">
              <div>
                <dt className="text-stone-500">Room number</dt>
                <dd>{room.room_number || "—"}</dd>
              </div>
              <div>
                <dt className="text-stone-500">Type</dt>
                <dd>{formatRoomTypeLabel(room.room_type)}</dd>
              </div>
              {room.room_name?.trim() ? (
                <div className="sm:col-span-2">
                  <dt className="text-stone-500">Name</dt>
                  <dd>{room.room_name}</dd>
                </div>
              ) : null}
              <div>
                <dt className="text-stone-500">Floor</dt>
                <dd>{room.floor_number ?? "—"}</dd>
              </div>
              <div>
                <dt className="text-stone-500">Capacity</dt>
                <dd>{room.capacity?.total_guests ?? "—"} guests</dd>
              </div>
            </dl>
          </section>

          <section className="space-y-2">
            <h3 className="font-semibold text-appointza-navy">Stay</h3>
            <dl className="grid gap-1.5 sm:grid-cols-2">
              <div>
                <dt className="text-stone-500">Check-in</dt>
                <dd>{effectiveCheckIn ? formatAppointzaDate(`${effectiveCheckIn.slice(0, 10)}T12:00:00`) || effectiveCheckIn : "—"}</dd>
              </div>
              <div>
                <dt className="text-stone-500">Check-out</dt>
                <dd>{effectiveCheckOut ? formatAppointzaDate(`${effectiveCheckOut.slice(0, 10)}T12:00:00`) || effectiveCheckOut : "—"}</dd>
              </div>
              {effectiveNights > 0 ? (
                <div>
                  <dt className="text-stone-500">Nights</dt>
                  <dd>{effectiveNights}</dd>
                </div>
              ) : null}
              {(activeStay?.persons ?? 0) > 0 ? (
                <div>
                  <dt className="text-stone-500">Booked guests</dt>
                  <dd>{activeStay!.persons}</dd>
                </div>
              ) : null}
            </dl>
            {(room.booking?.stays ?? []).length > 1 ? (
              <ul className="space-y-2 rounded-xl border border-stone-100 bg-stone-50/80 p-3 text-sm">
                {(room.booking?.stays ?? []).map((stay) => (
                  <li key={`${stay.booking_id}-${stay.check_in}`}>
                    <p className="font-medium text-appointza-navy">
                      {formatAppointzaDate(`${stay.check_in?.slice(0, 10)}T12:00:00`) || stay.check_in} → {formatAppointzaDate(`${stay.check_out?.slice(0, 10)}T12:00:00`) || stay.check_out}
                      {stay.booking_id ? (
                        <span className="ml-2 text-xs font-normal text-stone-500">
                          {stay.booking_id}
                        </span>
                      ) : null}
                      {stay.status ? (
                        <span className="ml-2 text-xs font-medium text-stone-600">
                          · {formatRoomStayStatus(stay.status, stay.closed)}
                        </span>
                      ) : null}
                    </p>
                    {stay.guest?.name ? (
                      <p className="text-xs text-stone-500">{stay.guest.name}</p>
                    ) : null}
                  </li>
                ))}
              </ul>
            ) : null}
          </section>

          <section className="space-y-2">
            <h3 className="font-semibold text-appointza-navy">Payment</h3>
            <dl className="grid gap-1.5 sm:grid-cols-2">
              <div>
                <dt className="text-stone-500">Status</dt>
                <dd>{paid ? "Paid" : "Balance due"}</dd>
              </div>
              <div>
                <dt className="text-stone-500">Summary</dt>
                <dd>{roomPaymentSummary(displayRoom)}</dd>
              </div>
              {total > 0 ? (
                <>
                  <div>
                    <dt className="text-stone-500">Total</dt>
                    <dd className="font-medium">{formatInr(total)}</dd>
                  </div>
                  <div>
                    <dt className="text-stone-500">Balance</dt>
                    <dd>{formatInr(balance)}</dd>
                  </div>
                </>
              ) : null}
            </dl>
          </section>

          {room.cleaning_assignment?.staff_name?.trim() ? (
            <section className="space-y-2">
              <h3 className="font-semibold text-appointza-navy">Housekeeping</h3>
              <p>{room.cleaning_assignment.staff_name}</p>
            </section>
          ) : null}

          {onStayAction && effectiveBookingId ? (
            <section className="space-y-3 border-t border-stone-100 pt-4">
              <h3 className="font-semibold text-appointza-navy">Booking actions</h3>
              <p className="text-xs text-stone-500">
                These update the stay status. Housekeeping status stays separate below.
              </p>
              {isEarlyCheckIn && earlyCheckInTooltip ? (
                <p className="text-xs text-amber-700">
                  {earlyCheckInTooltip}
                </p>
              ) : null}
              <div className="grid gap-2 sm:grid-cols-2">
                <Button
                  type="button"
                  variant="outline"
                  className="h-10 rounded-2xl"
                  disabled={busy || !allowConfirm}
                  onClick={() => onStayAction(displayRoom, "confirm")}
                >
                  Confirm
                </Button>
                <span title={isEarlyCheckIn ? earlyCheckInTooltip : undefined} className="inline-flex">
                  <Button
                    type="button"
                    variant="outline"
                    className="h-10 w-full rounded-2xl"
                    disabled={busy || !allowCheckIn}
                    onClick={() => onStayAction(displayRoom, "check_in")}
                  >
                    Check-in
                  </Button>
                </span>
                <Button
                  type="button"
                  variant="outline"
                  className="h-10 rounded-2xl"
                  disabled={busy || !allowCheckOut}
                  onClick={() => onStayAction(displayRoom, "check_out")}
                >
                  Check-out
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  className="h-10 rounded-2xl"
                  disabled={busy || !allowNoShow}
                  onClick={() => onStayAction(displayRoom, "no_show")}
                >
                  No-show
                </Button>
              </div>
              {allowCancel ? (
                <div className="space-y-2">
                  <label className="text-xs text-stone-500">
                    Cancel reason{isCheckedInStay ? " (required)" : ""}
                  </label>
                  <input
                    className="h-10 w-full rounded-xl border border-stone-200 px-3 text-sm"
                    value={cancelReason}
                    onChange={(e) => setCancelReason(e.target.value)}
                    placeholder={isCheckedInStay ? "Reason required for checked-in stay" : "Optional reason"}
                  />
                  {requiresCancelReason ? (
                    <p className="text-xs text-amber-700">
                      Enter a cancellation reason for checked-in bookings.
                    </p>
                  ) : null}
                  <Button
                    type="button"
                    variant="destructive"
                    className="h-10 w-full rounded-2xl"
                    disabled={busy || requiresCancelReason}
                    onClick={() =>
                      onStayAction(displayRoom, "cancel", { cancel_reason: cancelReason.trim() || undefined })
                    }
                  >
                    Cancel booking
                  </Button>
                </div>
              ) : isCheckedOutStay ? (
                <div className="space-y-1.5 rounded-xl border border-stone-200 bg-stone-50 px-3 py-2.5">
                  <Button
                    type="button"
                    variant="outline"
                    className="h-9 w-full rounded-xl text-stone-500"
                    disabled
                  >
                    Cancel booking (Disabled)
                  </Button>
                  <p className="text-xs text-stone-600">
                    Checked-out bookings cannot be cancelled.
                  </p>
                </div>
              ) : null}
              {allowEdit ? (
                <div className="space-y-2 rounded-xl border border-stone-100 bg-stone-50/80 p-3">
                  <p className="text-xs font-medium text-stone-600">Edit dates / guest</p>
                  <div className="grid gap-2 sm:grid-cols-2">
                    <input
                      type="date"
                      className="h-10 rounded-xl border border-stone-200 px-3 text-sm"
                      value={editCheckIn}
                      onChange={(e) => setEditCheckIn(e.target.value)}
                    />
                    <input
                      type="date"
                      className="h-10 rounded-xl border border-stone-200 px-3 text-sm"
                      value={editCheckOut}
                      onChange={(e) => setEditCheckOut(e.target.value)}
                    />
                    <input
                      className="h-10 rounded-xl border border-stone-200 px-3 text-sm sm:col-span-2"
                      value={editGuestName}
                      onChange={(e) => setEditGuestName(e.target.value)}
                      placeholder="Guest name"
                    />
                    <input
                      className="h-10 rounded-xl border border-stone-200 px-3 text-sm sm:col-span-2"
                      value={editGuestPhone}
                      onChange={(e) => setEditGuestPhone(e.target.value)}
                      placeholder="Guest phone"
                    />
                  </div>
                  <Button
                    type="button"
                    className="h-10 w-full rounded-2xl"
                    disabled={busy}
                    onClick={() =>
                      onStayAction(displayRoom, "edit", {
                        check_in: editCheckIn,
                        check_out: editCheckOut,
                        guest_name: editGuestName,
                        guest_phone: editGuestPhone,
                      })
                    }
                  >
                    Save booking edits
                  </Button>
                </div>
              ) : null}
            </section>
          ) : null}

          {canManage ? (
            <section className="space-y-3 border-t border-stone-100 pt-4">
              <h3 className="font-semibold text-appointza-navy">Housekeeping</h3>
              {onStatusChange ? (
                <Select
                  value={room.status || "available"}
                  onValueChange={(status) => onStatusChange(room, status)}
                  disabled={busy}
                >
                  <SelectTrigger className="h-10 w-full rounded-xl">
                    <SelectValue placeholder="Room status" />
                  </SelectTrigger>
                  <SelectContent>
                    {ROOM_STATUSES.map((s) => (
                      <SelectItem key={s.value} value={s.value}>
                        {s.label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              ) : null}
              <div className="flex flex-col gap-2 sm:flex-row">
                {onCheckout && allowCheckOut ? (
                  <Button
                    type="button"
                    variant="outline"
                    className="h-10 flex-1 rounded-2xl"
                    disabled={busy}
                    onClick={() => onCheckout(displayRoom)}
                  >
                    Checkout
                  </Button>
                ) : null}
                {onMarkClean ? (
                  <Button
                    type="button"
                    className="h-10 flex-1 rounded-2xl bg-gradient-coral text-white hover:opacity-95"
                    disabled={busy}
                    onClick={() => onMarkClean(room)}
                  >
                    Mark clean
                  </Button>
                ) : null}
              </div>
            </section>
          ) : null}
        </div>
      </SheetContent>
    </Sheet>
  );
}
