import { Component, type ErrorInfo, type ReactNode } from "react";
import { format } from "date-fns";
import { BedDouble, Eye, Loader2, Plus } from "lucide-react";

type RoomCardBoundaryState = { hasError: boolean };

class RoomCardErrorBoundary extends Component<
  { roomLabel: string; children: ReactNode },
  RoomCardBoundaryState
> {
  state: RoomCardBoundaryState = { hasError: false };

  static getDerivedStateFromError(): RoomCardBoundaryState {
    return { hasError: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error("Room card render error:", error, info.componentStack);
  }

  render() {
    if (this.state.hasError) {
      return (
        <div className="rounded-lg border border-amber-200 bg-amber-50/70 p-4 text-[13px] text-amber-900">
          <p className="font-semibold">{this.props.roomLabel}</p>
          <p className="mt-1 text-xs text-amber-800">
            Could not display this room record cleanly. Refresh or check booking data.
          </p>
        </div>
      );
    }
    return this.props.children;
  }
}
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { cn } from "@/lib/utils";
import { org } from "@/lib/orgTheme";
import { OrganisationRoom, ROOM_STATUSES } from "@/models/hospitality.model";
import {
  formatRoomTypeLabel,
  parseDateOnlyLocal,
  roomAvailabilityClassName,
} from "@/utils/roomAmenities.util";
import { resolveRoomStay, roomGuestName, roomGuestPhone } from "@/utils/roomBooking.util";
import { Link } from "react-router-dom";

type OrganizationCalendarRoomsViewProps = {
  selectedDate: Date;
  locationLabel: string;
  rooms: OrganisationRoom[];
  isLoading: boolean;
  occupiedCount: number;
  availableCount: number;
  reservedCount?: number;
  checkedInCount?: number;
  cleaningCount?: number;
  maintenanceCount?: number;
  busyRoomId?: number | null;
  onViewDetails?: (room: OrganisationRoom) => void;
  onStatusChange?: (room: OrganisationRoom, status: string) => void;
  onCheckout?: (room: OrganisationRoom) => void;
  onMarkClean?: (room: OrganisationRoom) => void;
  onCreateStay?: () => void;
};

function formatStayDate(value?: string | null) {
  const date = parseDateOnlyLocal(value);
  if (!date) return null;
  return date.toLocaleDateString("en-IN", { day: "numeric", month: "short" });
}

export function OrganizationCalendarRoomsView({
  selectedDate,
  locationLabel,
  rooms,
  isLoading,
  occupiedCount,
  availableCount,
  reservedCount = 0,
  checkedInCount = 0,
  cleaningCount = 0,
  maintenanceCount = 0,
  busyRoomId = null,
  onViewDetails,
  onStatusChange,
  onCheckout,
  onMarkClean,
  onCreateStay,
}: OrganizationCalendarRoomsViewProps) {
  return (
    <div className="min-w-0 space-y-4">
      <div className={cn(org.card, "p-4 sm:p-5")}>
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2 border-b border-[#eef1f5] pb-4">
          <div className="flex flex-wrap items-center gap-3">
            <h2 className="text-[15px] font-semibold text-[#1a1a1a]">
              {format(selectedDate, "EEEE, d MMMM yyyy")}
            </h2>
            {onCreateStay ? (
              <Button
                type="button"
                size="sm"
                className={cn(org.btnPrimary, "h-8 px-3 text-[12px]")}
                onClick={onCreateStay}
                disabled={rooms.length === 0}
              >
                <Plus className="mr-1.5 h-3.5 w-3.5" />
                New stay
              </Button>
            ) : null}
          </div>
          <div className="flex flex-wrap gap-2 text-[12px]">
            <Badge className="rounded-md border-transparent bg-[#ecfdf3] font-medium text-[#067647]">
              {availableCount} available
            </Badge>
            {reservedCount > 0 ? (
              <Badge className="rounded-md border-transparent bg-[#fff4e5] font-medium text-[#b54708]">
                {reservedCount} reserved
              </Badge>
            ) : null}
            {checkedInCount > 0 ? (
              <Badge className="rounded-md border-transparent bg-indigo-50 font-medium text-indigo-700">
                {checkedInCount} occupied
              </Badge>
            ) : null}
            {cleaningCount > 0 ? (
              <Badge className="rounded-md border-transparent bg-amber-50 font-medium text-amber-800">
                {cleaningCount} cleaning
              </Badge>
            ) : null}
            {maintenanceCount > 0 ? (
              <Badge className="rounded-md border-transparent bg-stone-100 font-medium text-stone-700">
                {maintenanceCount} unavailable
              </Badge>
            ) : null}
            {reservedCount === 0 && checkedInCount === 0 && occupiedCount > 0 ? (
              <Badge className="rounded-md border-transparent bg-[#fff4e5] font-medium text-[#b54708]">
                {occupiedCount} occupied / reserved
              </Badge>
            ) : null}
            <Badge
              variant="outline"
              className="rounded-md border-[#e6eaf0] font-medium text-[#667085]"
            >
              {rooms.length} room{rooms.length === 1 ? "" : "s"}
            </Badge>
          </div>
        </div>

        {locationLabel ? (
          <p className="mb-4 text-[13px] text-[#667085]">
            Location: <span className="font-medium text-[#344054]">{locationLabel}</span>
          </p>
        ) : null}

        {isLoading ? (
          <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3" aria-busy="true" aria-label="Loading rooms">
            {Array.from({ length: 3 }).map((_, idx) => (
              <div key={idx} className="h-52 animate-pulse rounded-lg border border-[#e6eaf0] bg-stone-100" />
            ))}
          </div>
        ) : rooms.length === 0 ? (
          <div className="rounded-lg border border-dashed border-[#e6eaf0] bg-[#f8fafc] px-4 py-10 text-center">
            <BedDouble className="mx-auto mb-3 h-10 w-10 text-[#d0d5dd]" />
            <p className="text-[13px] text-[#667085]">No rooms defined for this location.</p>
            <Button asChild variant="outline" className={cn(org.btnOutline, "mt-4")}>
              <Link to="/organization/hospitality?section=room-status">Add rooms</Link>
            </Button>
          </div>
        ) : (
          <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {rooms.map((room) => {
              // One source of truth: board availability_state (derived from stays + ops status).
              const state = room.availability_state || "Available";
              const isBusy = busyRoomId === room.id;
              const canManage = room.can_manage;
              const matchingStay = resolveRoomStay(room);
              const stayStatus = (matchingStay?.status || "").toLowerCase();
              const isCheckedOutStay = stayStatus === "checked_out";
              const isCheckedIn =
                !isCheckedOutStay &&
                ((room.status || "").toLowerCase() === "occupied" ||
                  (room.status || "").toLowerCase() === "checkout_pending" ||
                  state === "Occupied" ||
                  state === "Check-out");
              const guestName = room.guest?.name?.trim() ? roomGuestName(room) : null;
              const guestPhone = room.guest?.phone?.trim() ? roomGuestPhone(room) : null;
              const guestEmail = room.guest?.email?.trim() || "";
              const checkInLabel = formatStayDate(room.booking?.check_in);
              const checkOutLabel = formatStayDate(room.booking?.check_out);
              const nights = room.booking?.nights ?? 0;
              const bookingRef = room.booking?.booking_id?.trim() || "";
              const hasStayInfo = Boolean(bookingRef || guestName);
              const selectedKey = format(selectedDate, "yyyy-MM-dd");
              const isCheckoutDay =
                Boolean(room.booking?.check_out?.trim()) &&
                room.booking!.check_out!.slice(0, 10) === selectedKey;
              const checkoutTimeHint = isCheckoutDay
                ? state === "Check-out" || state === "Occupied"
                  ? "Checking out today"
                  : null
                : null;

              return (
                <RoomCardErrorBoundary
                  key={room?.id ?? bookingRef ?? Math.random()}
                  roomLabel={`Room ${room?.room_number || "—"}`}
                >
                <div
                  className="rounded-lg border border-[#e6eaf0] bg-white p-4 shadow-none"
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="text-[14px] font-semibold text-[#1a1a1a]">
                        Room {room.room_number}
                      </p>
                      <p className="text-[13px] text-[#667085]">
                        {room.room_name || formatRoomTypeLabel(room.room_type)} · Floor {room.floor_number}
                      </p>
                    </div>
                    <div className="flex shrink-0 flex-col items-end gap-1">
                      <Badge className={cn("shrink-0 border", roomAvailabilityClassName(state))}>
                        {state}
                      </Badge>
                      {isCheckedOutStay ? (
                        <Badge variant="outline" className="text-[11px] font-medium text-emerald-700 border-emerald-200 bg-emerald-50">
                          Checked out
                        </Badge>
                      ) : null}
                    </div>
                  </div>

                  {checkoutTimeHint ? (
                    <p className="mt-2 text-[12px] font-medium text-[#b54708]">{checkoutTimeHint}</p>
                  ) : null}

                  {canManage || hasStayInfo ? (
                    <div className="mt-3 space-y-1.5 rounded-lg border border-[#eef1f5] bg-[#f8fafc] px-3 py-2.5">
                      {!isCheckedOutStay ? (
                        <>
                          <p className="text-[13px] font-semibold text-[#1a1a1a]">
                            {guestName || "Guest details"}
                          </p>
                          {guestPhone ? (
                            <p className="text-[13px] text-[#667085]">{guestPhone}</p>
                          ) : null}
                          {guestEmail ? (
                            <p className="text-[12px] text-[#98a2b3]">{guestEmail}</p>
                          ) : null}
                        </>
                      ) : (
                        <p className="text-[12px] font-medium text-emerald-800">
                          Completed stay{guestName ? ` · ${guestName}` : ""}
                        </p>
                      )}
                      {checkInLabel || checkOutLabel ? (
                        <p className="text-[12px] text-[#667085]">
                          Stay: {checkInLabel || "—"} – {checkOutLabel || "—"}
                          {(nights ?? 0) > 0
                            ? ` · ${nights} night${nights === 1 ? "" : "s"}`
                            : ""}
                        </p>
                      ) : null}
                      {bookingRef ? (
                        <p className="text-[12px] text-[#98a2b3]">Ref {bookingRef}</p>
                      ) : null}
                    </div>
                  ) : null}

                  {canManage ? (
                    <div className="mt-3 space-y-2">
                      {onStatusChange ? (
                        <Select
                          value={room.status || "available"}
                          onValueChange={(status) => onStatusChange(room, status)}
                          disabled={isBusy}
                        >
                          <SelectTrigger className={org.selectTrigger}>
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

                      <div className="flex flex-col gap-2">
                        {onViewDetails ? (
                          <Button
                            type="button"
                            variant="outline"
                            className={cn(org.btnOutline, "h-9 w-full")}
                            disabled={isBusy}
                            onClick={() => onViewDetails(room)}
                          >
                            {isBusy ? (
                              <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                            ) : (
                              <Eye className="mr-1.5 h-4 w-4" />
                            )}
                            View customer details
                          </Button>
                        ) : null}
                        <div className="flex gap-2">
                          {onCheckout && isCheckedIn && state !== "Cleaning" && (room.status || "").toLowerCase() !== "cleaning" ? (
                            <Button
                              type="button"
                              className={cn(org.btnPrimary, "h-9 w-full")}
                              disabled={isBusy}
                              onClick={() => onCheckout(room)}
                            >
                              Checkout — room available
                            </Button>
                          ) : null}
                          {onMarkClean &&
                          (state === "Cleaning" ||
                            (room.status || "").toLowerCase() === "cleaning") ? (
                            <Button
                              type="button"
                              variant="outline"
                              className={cn(org.btnOutline, "h-9 w-full")}
                              disabled={isBusy}
                              onClick={() => onMarkClean(room)}
                            >
                              Mark clean
                            </Button>
                          ) : null}
                        </div>
                      </div>
                    </div>
                  ) : null}
                </div>
                </RoomCardErrorBoundary>
              );
            })}
          </div>
        )}

        <p className="mt-4 text-[12px] text-[#98a2b3]">
          Reserved and occupied rooms show guest details for the selected date. Full board also
          available under{" "}
          <Link
            to="/organization/hospitality?section=room-status"
            className="font-medium text-[#2a5af5] hover:underline"
          >
            Hospitality → Room status
          </Link>
          .
        </p>
      </div>
    </div>
  );
}

export default OrganizationCalendarRoomsView;
