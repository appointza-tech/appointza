import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { OrganisationRoom } from "@/models/hospitality.model";
import {
  amenityLabels,
  formatRoomTypeLabel,
} from "@/utils/roomAmenities.util";
import { getActiveStayOnDate, getNextUpcomingStay } from "@/utils/roomBooking.util";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";

type RoomCardPreviewProps = {
  room: OrganisationRoom;
};

export function RoomCardPreview({ room }: RoomCardPreviewProps) {
  const amenitiesText = amenityLabels(room.amenities ?? []).join(" | ");
  const roomCode = room.booking_rules.room_code || `room-${room.room_number}`.toLowerCase();
  const weekdayPrice = room.pricing.price_per_night;
  const weekendPrice = room.pricing.weekend_price;
  const now = new Date();
  const todayKey = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
  const activeToday = getActiveStayOnDate(room, todayKey);
  const upcoming = !activeToday ? getNextUpcomingStay(room, todayKey) : null;

  return (
    <Card className="overflow-hidden border-orange-100 bg-gradient-to-br from-orange-50/50 to-white">
      <CardHeader className="pb-2">
        <p className="text-xs font-medium uppercase tracking-wide text-stone-500">Room Card Preview</p>
        <CardTitle className="text-xl text-stone-900">
          Room {room.room_number || "—"}
        </CardTitle>
        <p className="text-sm capitalize text-stone-600">{formatRoomTypeLabel(room.room_type)}</p>
      </CardHeader>
      <CardContent className="space-y-3 text-sm text-stone-700">
        {activeToday?.guest?.name ? (
          <p>
            <span className="font-medium">Guest:</span> {activeToday.guest.name}
          </p>
        ) : upcoming?.guest?.name ? (
          <p className="text-stone-600">
            <span className="font-medium">Upcoming stay:</span> {upcoming.guest.name} (
            {new Date(`${upcoming.check_in.slice(0, 10)}T12:00:00`).toLocaleDateString("en-IN", {
              day: "numeric",
              month: "short",
            })}
            )
          </p>
        ) : null}

        {activeToday?.check_out ? (
          <p>
            <span className="font-medium">Check-out:</span>{" "}
            {new Date(`${activeToday.check_out.slice(0, 10)}T12:00:00`).toLocaleDateString("en-IN", {
              day: "numeric",
              month: "short",
              year: "numeric",
            })}
          </p>
        ) : null}

        {weekdayPrice > 0 || weekendPrice > 0 ? (
          <p className="font-medium text-stone-900">
            {weekdayPrice > 0 ? `${formatAppointzaInr(weekdayPrice)}/night weekday` : ""}
            {weekdayPrice > 0 && weekendPrice > 0 ? " · " : ""}
            {weekendPrice > 0 ? `${formatAppointzaInr(weekendPrice)}/night weekend` : ""}
          </p>
        ) : null}

        {amenitiesText ?
          <p className="text-xs leading-relaxed text-stone-600">{amenitiesText}</p>
        : null}

        <p className="text-xs text-stone-400">ID: {roomCode}</p>
      </CardContent>
    </Card>
  );
}
