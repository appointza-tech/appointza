import { useCallback, useMemo } from "react";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";
import { ArrowLeft, Loader2, Save } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { cn } from "@/lib/utils";
import {
  OrganisationRoom,
  RoomBookingRulesData,
  ROOM_TYPES,
  statusClassName,
} from "@/models/hospitality.model";
import { RoomCardPreview } from "@/components/organization/RoomCardPreview";
import { OrgImageAssetField } from "@/components/organization/OrgImageAssetField";
import {
  ROOM_AMENITY_GROUPS,
  defaultRoomCode,
} from "@/utils/roomAmenities.util";
import { formatAppointzaDate, formatRoomStayStatus } from "@/utils/appointzaFormatters";
import {
  resolveActiveCurrentOrUpcomingStay,
  validateOrganisationRoomDraft,
} from "@/utils/roomBooking.util";

function normalizeBookingRules(raw: unknown): RoomBookingRulesData {
  const defaults = new RoomBookingRulesData();
  if (!raw) return defaults;
  if (typeof raw === "string") {
    try {
      const parsed = JSON.parse(raw);
      return parsed && typeof parsed === "object" ? { ...defaults, ...parsed } : defaults;
    } catch {
      return defaults;
    }
  }
  if (typeof raw === "object") {
    return { ...defaults, ...(raw as Partial<RoomBookingRulesData>) };
  }
  return defaults;
}

type RoomEditorFormProps = {
  draft: OrganisationRoom;
  existingRooms?: OrganisationRoom[];
  onChange: (room: OrganisationRoom) => void;
  onSave: () => void;
  onCancel: () => void;
  saving: boolean;
  onOpenRoomStatus?: (roomId: number) => void;
  /** When true, header/footer actions are handled by the parent panel. */
  embedded?: boolean;
};

function SectionCard({
  step,
  title,
  children,
}: {
  step: number;
  title: string;
  children: React.ReactNode;
}) {
  return (
    <Card>
      <CardHeader className="pb-3">
        <CardTitle className="text-base">
          {step} · {title}
        </CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">{children}</CardContent>
    </Card>
  );
}

export function RoomEditorForm({
  draft,
  existingRooms = [],
  onChange,
  onSave,
  onCancel,
  saving,
  onOpenRoomStatus,
  embedded = false,
}: RoomEditorFormProps) {
  const validation = useMemo(
    () => validateOrganisationRoomDraft(draft, existingRooms),
    [draft, existingRooms],
  );
  const patch = useCallback(
    (partial: Partial<OrganisationRoom>) => onChange({ ...draft, ...partial }),
    [draft, onChange],
  );

  const patchCapacity = (partial: Partial<OrganisationRoom["capacity"]>) => {
    const capacity = { ...draft.capacity, ...partial };
    if (partial.adults_allowed !== undefined || partial.children_allowed !== undefined) {
      capacity.total_guests = capacity.adults_allowed + capacity.children_allowed;
    }
    onChange({ ...draft, capacity });
  };

  const patchPricing = (partial: Partial<OrganisationRoom["pricing"]>) =>
    onChange({ ...draft, pricing: { ...draft.pricing, ...partial } });

  const safeRules = useMemo(() => normalizeBookingRules(draft.booking_rules), [draft.booking_rules]);

  const patchRules = (partial: Partial<OrganisationRoom["booking_rules"]>) =>
    onChange({ ...draft, booking_rules: { ...safeRules, ...partial } });

  const toggleAmenity = (id: string) => {
    const set = new Set(draft.amenities ?? []);
    if (set.has(id)) set.delete(id);
    else set.add(id);
    onChange({ ...draft, amenities: [...set] });
  };

  const gallery = draft.gallery_photos ?? [];
  const galleryIds = gallery.map((id) => Number(id)).filter((id) => id > 0);

  const updateGallery = (ids: number[]) => {
    const nextGallery = ids.map(String);
    onChange({
      ...draft,
      gallery_photos: nextGallery,
      main_photo:
        draft.main_photo && nextGallery.includes(draft.main_photo) ?
          draft.main_photo
        : nextGallery[0] ?? "",
    });
  };

  return (
    <div className="space-y-6">
      {!embedded ?
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Button type="button" variant="ghost" onClick={onCancel} className="rounded-xl">
            <ArrowLeft className="mr-2 h-4 w-4" />
            Back to rooms
          </Button>
          <Button type="button" onClick={onSave} disabled={saving || !validation.isValid}>
            {saving ?
              <Loader2 className="mr-2 h-4 w-4 animate-spin" />
            : <Save className="mr-2 h-4 w-4" />}
            Save room
          </Button>
        </div>
      : null}

      <RoomCardPreview room={draft} />

      <SectionCard step={1} title="Room Master — Basic Details">
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="space-y-1">
            <Label>Room ID</Label>
            <Input
              value={safeRules.room_code}
              placeholder={defaultRoomCode(draft.room_number)}
              onChange={(e) => patchRules({ room_code: e.target.value })}
            />
          </div>
          <div className="space-y-1">
            <Label>Room Number *</Label>
            <Input
              value={draft.room_number}
              onChange={(e) => {
                const room_number = e.target.value;
                const nextRules = { ...safeRules };
                const currentCode = nextRules.room_code.trim();
                const previousAutoCode = defaultRoomCode(draft.room_number);
                if (!currentCode || currentCode === previousAutoCode) {
                  nextRules.room_code = defaultRoomCode(room_number);
                }
                onChange({ ...draft, room_number, booking_rules: nextRules });
              }}
            />
            {validation.errors.room_number ? (
              <p className="text-xs text-red-600">{validation.errors.room_number}</p>
            ) : null}
          </div>
          <div className="space-y-1">
            <Label>Room Name</Label>
            <Input
              value={draft.room_name}
              placeholder="Twin Room"
              onChange={(e) => patch({ room_name: e.target.value })}
            />
          </div>
          <div className="space-y-1 sm:col-span-2">
            <Label htmlFor="room-description">Description</Label>
            <Textarea
              id="room-description"
              rows={2}
              value={safeRules.description ?? ""}
              placeholder="Short description of the room, view, or highlights"
              onChange={(e) => patchRules({ description: e.target.value })}
            />
          </div>
          <div className="space-y-1">
            <Label>Floor</Label>
            <Input
              type="number"
              value={draft.floor_number}
              onChange={(e) => patch({ floor_number: Number(e.target.value) || 1 })}
            />
          </div>
          <div className="space-y-1">
            <Label>Building / Block</Label>
            <Input
              value={draft.building_wing}
              placeholder="Main Block"
              onChange={(e) => patch({ building_wing: e.target.value })}
            />
          </div>
          <div className="space-y-1">
            <Label>Room Type</Label>
            <Select value={draft.room_type} onValueChange={(v) => patch({ room_type: v })}>
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {ROOM_TYPES.map((type) => (
                  <SelectItem key={type} value={type} className="capitalize">
                    {type}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        </div>
      </SectionCard>

      <SectionCard step={2} title="Room Capacity">
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <div className="space-y-1">
            <Label>Adults Allowed *</Label>
            <Input
              type="number"
              min={1}
              value={draft.capacity.adults_allowed}
              onChange={(e) => patchCapacity({ adults_allowed: Number(e.target.value) || 0 })}
            />
          </div>
          <div className="space-y-1">
            <Label>Children Allowed</Label>
            <Input
              type="number"
              min={0}
              value={draft.capacity.children_allowed}
              onChange={(e) => patchCapacity({ children_allowed: Number(e.target.value) || 0 })}
            />
          </div>
          <div className="space-y-1">
            <Label>Total Guests Capacity</Label>
            <Input type="number" value={draft.capacity.total_guests} readOnly className="bg-stone-50" />
          </div>
        </div>
        {validation.errors.capacity ? (
          <p className="text-xs text-red-600">{validation.errors.capacity}</p>
        ) : null}
        <div className="rounded-xl border border-stone-100 bg-stone-50/80 p-4">
          <p className="text-sm font-medium text-stone-800">Extra beds</p>
          <p className="text-xs text-stone-500">
            Roll-away or mattress beds beyond the room&apos;s standard beds.
          </p>
          <div className="mt-3 grid gap-4 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Max extra beds allowed</Label>
              <Input
                type="number"
                min={0}
                value={draft.capacity.extra_beds_allowed}
                onChange={(e) =>
                  patchCapacity({ extra_beds_allowed: Number(e.target.value) || 0 })
                }
              />
            </div>
            <div className="space-y-1">
              <Label>Charge per extra bed / night (₹)</Label>
              <Input
                type="number"
                min={0}
                value={draft.pricing.extra_guest_charge || ""}
                onChange={(e) =>
                  patchPricing({ extra_guest_charge: Number(e.target.value) || 0 })
                }
              />
            </div>
          </div>
        </div>
      </SectionCard>

      <SectionCard step={3} title="Pricing">
        <CardDescription className="-mt-2">
          Mon–Thu uses weekday rate; Fri–Sun uses weekend rate when set.
        </CardDescription>
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="space-y-1">
            <Label>Weekday Price (₹ / night) *</Label>
            <Input
              type="number"
              min={1}
              value={draft.pricing.price_per_night === 0 ? "" : draft.pricing.price_per_night}
              onChange={(e) =>
                patchPricing({
                  price_per_night: e.target.value === "" ? 0 : Number(e.target.value),
                })
              }
            />
            {validation.errors.price_per_night ? (
              <p className="text-xs text-red-600">{validation.errors.price_per_night}</p>
            ) : null}
          </div>
          <div className="space-y-1">
            <Label>Weekend Price (₹ / night)</Label>
            <Input
              type="number"
              min={0}
              value={draft.pricing.weekend_price === 0 ? "" : draft.pricing.weekend_price}
              onChange={(e) =>
                patchPricing({
                  weekend_price: e.target.value === "" ? 0 : Number(e.target.value),
                })
              }
            />
            {validation.errors.weekend_price ? (
              <p className="text-xs text-red-600">{validation.errors.weekend_price}</p>
            ) : null}
          </div>
        </div>
      </SectionCard>

      <SectionCard step={4} title="Room Amenities">
        <div className="space-y-5">
          {ROOM_AMENITY_GROUPS.map((group) => (
            <div key={group.title}>
              <p className="mb-2 text-sm font-semibold text-stone-800">{group.title}</p>
              <div className="flex flex-wrap gap-2">
                {group.items.map((item) => {
                  const checked = (draft.amenities ?? []).includes(item.id);
                  return (
                    <label
                      key={item.id}
                      className={cn(
                        "flex cursor-pointer items-center gap-2 rounded-xl border px-3 py-2 text-sm transition-colors",
                        checked ?
                          "border-orange-300 bg-orange-50 text-stone-900"
                        : "border-stone-200 bg-white hover:border-orange-200",
                      )}
                    >
                      <Checkbox checked={checked} onCheckedChange={() => toggleAmenity(item.id)} />
                      <span>
                        {item.emoji} {item.label}
                      </span>
                    </label>
                  );
                })}
              </div>
            </div>
          ))}
        </div>
      </SectionCard>

      <SectionCard step={5} title="Room Images">
        <p className="text-sm text-stone-600">
          Upload or pick room photos from organisation assets. Choose which image is the main photo.
        </p>
        <OrgImageAssetField
          label="Room photos"
          imageIds={galleryIds}
          onChange={updateGallery}
          multiple
          idPrefix="room-photos"
        />
        {galleryIds.length > 0 ? (
          <div className="flex flex-wrap gap-2">
            <p className="w-full text-xs font-medium text-stone-500">Main photo</p>
            {galleryIds.map((id) => (
              <Button
                key={id}
                type="button"
                size="sm"
                variant={draft.main_photo === String(id) ? "default" : "outline"}
                className={cn(
                  "rounded-xl",
                  draft.main_photo === String(id) && "bg-gradient-coral text-white",
                )}
                onClick={() => patch({ main_photo: String(id) })}
              >
                Image #{id}
              </Button>
            ))}
          </div>
        ) : null}
        <div className="space-y-1">
          <Label>Room Video URL (optional)</Label>
          <Input
            value={safeRules.video_url}
            placeholder="https://youtube.com/..."
            onChange={(e) => patchRules({ video_url: e.target.value })}
          />
        </div>
      </SectionCard>

      <SectionCard step={6} title="Booked stays">
        {(draft.booking?.stays ?? []).length > 0 ? (
          <ul className="space-y-2 text-sm">
            {(draft.booking?.stays ?? []).map((stay) => {
              const stayStatusText = formatRoomStayStatus(stay.status, stay.closed);
              const stayKey = (stay.status || "").trim().toLowerCase();
              const badgeTone =
                stayKey === "cancelled"
                  ? "bg-red-100 text-red-700"
                  : stayKey === "no_show"
                    ? "bg-zinc-100 text-zinc-700"
                    : stayKey === "checked_out" || stay.closed
                      ? "bg-emerald-100 text-emerald-800"
                      : stayKey === "checked_in"
                        ? "bg-indigo-100 text-indigo-800"
                        : statusClassName("reserved");
              const inFormatted = formatAppointzaDate(`${stay.check_in?.slice(0, 10)}T12:00:00`) || stay.check_in;
              const outFormatted = formatAppointzaDate(`${stay.check_out?.slice(0, 10)}T12:00:00`) || stay.check_out;
              return (
                <li
                  key={`${stay.booking_id}-${stay.check_in}`}
                  className="rounded-xl border border-stone-100 bg-stone-50/80 px-3 py-2"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <p className="font-medium text-appointza-navy">
                      {inFormatted} → {outFormatted}
                    </p>
                    <Badge className={cn("h-5 text-[10px] font-medium", badgeTone)}>
                      {stayStatusText}
                    </Badge>
                  </div>
                  {stay.booking_id ? (
                    <p className="text-xs text-stone-500">{stay.booking_id}</p>
                  ) : null}
                  {stay.guest?.name ? (
                    <p className="text-xs text-stone-500">{stay.guest.name}</p>
                  ) : null}
                </li>
              );
            })}
          </ul>
        ) : (
          <p className="text-sm text-stone-500">No stays on this room yet.</p>
        )}
      </SectionCard>

      <SectionCard step={7} title="Current / Upcoming Stay">
        {(() => {
          const activeStay = resolveActiveCurrentOrUpcomingStay(draft);
          if (!activeStay) {
            return <p className="text-sm text-stone-500">No active guest stay for this room.</p>;
          }
          const stayGuest = activeStay.guest;
          const stayCheckIn = activeStay.check_in || "";
          const stayCheckOut = activeStay.check_out || "";
          const stayPayment = activeStay.payment;
          const bookedPersons = activeStay.persons ?? 0;
          return (
          <div className="space-y-2 text-sm text-stone-700">
            <Badge className="mb-1 h-5 bg-blue-100 text-[10px] font-medium text-blue-700">
              {formatRoomStayStatus(activeStay.status, activeStay.closed)}
            </Badge>
            {stayGuest?.name ?
              <p>
                <span className="font-medium">Name:</span> {stayGuest.name}
              </p>
            : null}
            {stayGuest?.phone ?
              <p>
                <span className="font-medium">Phone:</span> {stayGuest.phone}
              </p>
            : null}
            {stayCheckIn ?
              <p>
                <span className="font-medium">Check-in:</span>{" "}
                {formatAppointzaDate(`${stayCheckIn.slice(0, 10)}T12:00:00`) || stayCheckIn}
              </p>
            : null}
            {stayCheckOut ?
              <p>
                <span className="font-medium">Check-out:</span>{" "}
                {formatAppointzaDate(`${stayCheckOut.slice(0, 10)}T12:00:00`) || stayCheckOut}
              </p>
            : null}
            <p>
              <span className="font-medium">Guests:</span>{" "}
              {bookedPersons > 0
                ? `${bookedPersons} guest${bookedPersons === 1 ? "" : "s"} · max ${draft.capacity.total_guests}`
                : `max ${draft.capacity.total_guests}`}
            </p>
            {stayPayment && stayPayment.total > 0 ?
              <p>
                <span className="font-medium">Payment:</span>{" "}
                {formatAppointzaInr(stayPayment.paid)} paid · {formatAppointzaInr(stayPayment.balance)} balance
              </p>
            : null}
            {draft.id > 0 && onOpenRoomStatus ?
              <Button
                type="button"
                variant="link"
                className="h-auto p-0 text-orange-600"
                onClick={() => onOpenRoomStatus(draft.id)}
              >
                Manage on Status Board →
              </Button>
            : null}
          </div>
          );
        })()}
      </SectionCard>

      <Card>
        <CardHeader className="pb-3">
          <CardTitle className="text-base">Operations</CardTitle>
          <CardDescription>
            Housekeeping assignments and live board actions are managed from Room status.
          </CardDescription>
        </CardHeader>
        <CardContent>
          {draft.cleaning_assignment?.staff_name ?
            <p className="text-sm text-stone-600">
              Assigned to {draft.cleaning_assignment.staff_name}
            </p>
          : <p className="text-sm text-stone-500">No cleaning assignment.</p>}
          {draft.id > 0 && onOpenRoomStatus ?
            <Button
              type="button"
              variant="outline"
              className="mt-3"
              onClick={() => onOpenRoomStatus(draft.id)}
            >
              Open Room Status Board
            </Button>
          : null}
        </CardContent>
      </Card>

      {!embedded ?
        <div className="flex justify-end border-t border-stone-100 pt-4">
          <Button type="button" onClick={onSave} disabled={saving || !validation.isValid}>
            {saving ?
              <Loader2 className="mr-2 h-4 w-4 animate-spin" />
            : <Save className="mr-2 h-4 w-4" />}
            Save room
          </Button>
        </div>
      : null}
    </div>
  );
}
