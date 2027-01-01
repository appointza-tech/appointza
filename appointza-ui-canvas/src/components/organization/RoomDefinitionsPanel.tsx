import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate, useSearchParams } from "react-router-dom";
import { BedDouble, Loader2, MapPin, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useToast } from "@/hooks/use-toast";
import { useAuth } from "@/contexts/AuthContext";
import { OrganisationRoom, emptyRoom, normalizeOrganisationRoom } from "@/models/hospitality.model";
import { hospitalityService } from "@/services/hospitality.service";
import { organisationRoomsQueryKey } from "@/hooks/useOrganisationRooms";
import { formatAppointzaInr } from "@/utils/appointzaFormatters";
import {
  ROOM_PAGE_SIZE,
  useOrganisationRoomsInfinite,
} from "@/hooks/useOrganisationRoomsInfinite";
import { RoomEditorForm } from "@/components/organization/RoomEditorForm";
import { RoomPhotos } from "@/components/public/RoomPhotos";
import { roomPhotoName } from "@/utils/roomPhotos.util";
import { ResponsiveEditSheet } from "@/components/organization/ResponsiveEditSheet";
import { cloneRoom, defaultRoomCode, formatRoomTypeLabel } from "@/utils/roomAmenities.util";
import {
  getActiveStayOnDate,
  getNextUpcomingStay,
  validateOrganisationRoomDraft,
} from "@/utils/roomBooking.util";
import { cn } from "@/lib/utils";
import { org } from "@/lib/orgTheme";
import { todayAppointzaIso } from "@/utils/appointzaFormatters";
import { RegisterCreateSkipButton } from "@/components/onboarding/RegisterCreateSkipButton";
import {
  BUSINESS_CREATE_PATH,
  clearRegisterCreateReturn,
  isRegisterCreateFlow,
  readRegisterCreateReturn,
} from "@/utils/businessOnboarding.util";

type RoomDefinitionsPanelProps = {
  locationId: number;
  locationName?: string;
  onOpenRoomStatus?: (roomId: number) => void;
};

export function RoomDefinitionsPanel({
  locationId,
  locationName,
  onOpenRoomStatus,
}: RoomDefinitionsPanelProps) {
  const { toast } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = useAuth();
  const organisationId = user?.organisationid ?? 0;

  const {
    data: roomPages,
    isLoading: loading,
    isFetchingNextPage,
    hasNextPage,
    fetchNextPage,
  } = useOrganisationRoomsInfinite({
    organisationId,
    locationId,
  });

  const rooms = useMemo(
    () => (roomPages?.pages ?? []).flat(),
    [roomPages],
  );

  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string>("");
  const [deleting, setDeleting] = useState(false);
  const [search, setSearch] = useState("");
  const [editorOpen, setEditorOpen] = useState(false);
  const [draft, setDraft] = useState(() => emptyRoom(organisationId, locationId));
  const openedFromUrlRef = useRef<number | null>(null);
  const closingEditorRef = useRef(false);
  const prevLocationIdRef = useRef(locationId);

  useEffect(() => {
    if (prevLocationIdRef.current === locationId) return;
    const previousLocationId = prevLocationIdRef.current;
    prevLocationIdRef.current = locationId;
    if (previousLocationId <= 0 || locationId <= 0) return;

    setEditorOpen(false);
    openedFromUrlRef.current = null;
    setDraft(emptyRoom(organisationId, locationId));
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        next.delete("roomId");
        return next;
      },
      { replace: true },
    );
  }, [locationId, organisationId, setSearchParams]);

  const filteredRooms = useMemo(() => {
    const q = search.trim().toLowerCase();
    if (!q) return rooms;
    return rooms.filter((room) =>
      `${room.room_number} ${room.room_name} ${room.room_type} ${room.booking_rules.room_code}`
        .toLowerCase()
        .includes(q),
    );
  }, [rooms, search]);

  const syncEditorUrl = useCallback(
    (roomId?: number) => {
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          if (roomId && roomId > 0) next.set("roomId", String(roomId));
          else next.delete("roomId");
          return next;
        },
        { replace: true },
      );
    },
    [setSearchParams],
  );

  const closeEditor = useCallback(() => {
    if (saving || deleting) return;
    closingEditorRef.current = true;
    setEditorOpen(false);
    openedFromUrlRef.current = null;
    syncEditorUrl();
  }, [deleting, saving, syncEditorUrl]);

  const openCreate = () => {
    if (locationId <= 0) {
      toast({
        title: "Select a location",
        description: "Choose a business location before adding rooms.",
        variant: "destructive",
      });
      return;
    }
    closingEditorRef.current = false;
    openedFromUrlRef.current = null;
    const room = emptyRoom(organisationId, locationId);
    setDraft(room);
    setSaveError("");
    syncEditorUrl();
    setEditorOpen(true);
  };

  const openEdit = useCallback(
    (room: OrganisationRoom) => {
      const normalized = normalizeOrganisationRoom(room);
      const roomLocationId = Number(normalized.organisation_location_id) || 0;
      const activeLocationId = Number(locationId) || 0;

      if (roomLocationId > 0 && activeLocationId > 0 && roomLocationId !== activeLocationId) {
        toast({
          title: "Room belongs to another location",
          description: "Switch to the correct business location to edit this room.",
          variant: "destructive",
        });
        return;
      }

      const cloned = cloneRoom(normalized);
      if (activeLocationId > 0) {
        cloned.organisation_location_id = activeLocationId;
      }
      if (!cloned.booking_rules.room_code.trim()) {
        cloned.booking_rules.room_code = defaultRoomCode(cloned.room_number);
      }
      closingEditorRef.current = false;
      openedFromUrlRef.current = cloned.id;
      setDraft(cloned);
      setSaveError("");
      syncEditorUrl(cloned.id);
      setEditorOpen(true);
    },
    [locationId, syncEditorUrl, toast],
  );

  useEffect(() => {
    const roomId = Number(searchParams.get("roomId") || 0);
    if (roomId <= 0) {
      closingEditorRef.current = false;
      return;
    }
    if (closingEditorRef.current || loading || locationId <= 0) return;
    if (openedFromUrlRef.current === roomId && editorOpen) return;

    const room = rooms.find((item) => Number(item.id) === roomId);
    if (room) {
      openEdit(room);
    }
  }, [editorOpen, loading, locationId, openEdit, rooms, searchParams]);

  const validation = useMemo(
    () => validateOrganisationRoomDraft(draft, rooms),
    [draft, rooms],
  );

  const saveRoom = async () => {
    if (locationId <= 0) {
      toast({
        title: "Select a location",
        description: "Choose a business location before saving rooms.",
        variant: "destructive",
      });
      return;
    }
    if (!validation.isValid) {
      const firstErr =
        validation.errors.room_number ||
        validation.errors.capacity ||
        validation.errors.price_per_night ||
        validation.errors.weekend_price ||
        "Please fix validation errors before saving.";
      setSaveError(firstErr);
      toast({ title: "Validation error", description: firstErr, variant: "destructive" });
      return;
    }
    setSaveError("");
    setSaving(true);
    try {
      const payload = cloneRoom(draft);
      payload.organisation_id = organisationId;
      payload.organisation_location_id = locationId;
      if (!payload.booking_rules.room_code.trim()) {
        payload.booking_rules.room_code = defaultRoomCode(payload.room_number);
      }
      if (payload.gallery_photos.length > 0) {
        payload.main_photo = payload.main_photo || payload.gallery_photos[0];
      }
      const wasCreate = !(payload.id > 0);
      const savedRoom = normalizeOrganisationRoom(await hospitalityService.saveRoom(payload));
      const roomKey = organisationRoomsQueryKey(organisationId, locationId);
      const pagedKey = [...roomKey, "paged"] as const;
      queryClient.setQueryData<OrganisationRoom[]>(roomKey, (prev) => {
        const list = prev ?? [];
        if (wasCreate) return [...list, savedRoom];
        return list.map((r) => (r.id === savedRoom.id ? savedRoom : r));
      });
      queryClient.setQueryData<{ pages: OrganisationRoom[][]; pageParams: number[] }>(pagedKey, (prev) => {
        if (!prev?.pages?.length) {
          return wasCreate ? { pages: [[savedRoom]], pageParams: [0] } : prev;
        }
        if (wasCreate) {
          const pages = prev.pages.map((page) => [...page]);
          const last = pages.length - 1;
          pages[last] = [...pages[last], savedRoom];
          return { ...prev, pages };
        }
        return {
          ...prev,
          pages: prev.pages.map((page) =>
            page.map((r) => (r.id === savedRoom.id ? savedRoom : r)),
          ),
        };
      });
      // BUG-68: close editor + clear saving immediately; do not wait on refetch.
      closingEditorRef.current = true;
      openedFromUrlRef.current = null;
      setEditorOpen(false);
      syncEditorUrl();
      toast({ title: "Saved", description: "Room saved successfully." });
      setSaving(false);
      void queryClient.invalidateQueries({ queryKey: roomKey });
      window.dispatchEvent(new CustomEvent("appointza:rooms-changed"));

      if (wasCreate && isRegisterCreateFlow()) {
        const returnTo = readRegisterCreateReturn() || BUSINESS_CREATE_PATH;
        clearRegisterCreateReturn();
        navigate(returnTo, { replace: true });
      }
    } catch (error) {
      const message = error instanceof Error ? error.message : "Could not save room.";
      setSaveError(message);
      toast({
        title: "Save failed",
        description: message,
        variant: "destructive",
      });
      setSaving(false);
    }
  };

  const deleteRoom = async () => {
    if (draft.id <= 0) return;
    const label = draft.room_name || `Room ${draft.room_number}`;
    if (!window.confirm(`Delete ${label}? This cannot be undone.`)) return;

    setDeleting(true);
    try {
      await hospitalityService.deleteRoom({
        id: draft.id,
        organisation_id: organisationId,
      });
      setEditorOpen(false);
      openedFromUrlRef.current = null;
      syncEditorUrl();
      toast({ title: "Deleted", description: "Room removed." });
      const roomKey = organisationRoomsQueryKey(organisationId, locationId);
      await queryClient.invalidateQueries({ queryKey: roomKey });
      await queryClient.refetchQueries({ queryKey: roomKey });
      window.dispatchEvent(new CustomEvent("appointza:rooms-changed"));
    } catch (error) {
      toast({
        title: "Delete failed",
        description: error instanceof Error ? error.message : "Unknown error",
        variant: "destructive",
      });
    } finally {
      setDeleting(false);
    }
  };

  const editorTitle =
    draft.id > 0 ?
      `Edit — ${draft.room_name || `Room ${draft.room_number}`}`
    : "Add room";

  if (organisationId <= 0) {
    return <p className="text-[13px] text-[#667085]">Sign in with an organisation account.</p>;
  }

  if (locationId <= 0) {
    return (
      <div className="rounded-lg border border-[#e6eaf0] bg-white px-4 py-12 text-center">
        <MapPin className="mx-auto mb-3 h-9 w-9 text-[#d0d5dd]" />
        <p className="mb-4 text-[13px] text-[#667085]">
          Select a business location above to manage rooms for that property.
        </p>
        <RegisterCreateSkipButton fallbackOffering="stay" />
      </div>
    );
  }

  return (
    <>
      <div className="space-y-4">
        {locationName ?
          <p className="flex items-center gap-1.5 text-[13px] text-[#667085]">
            <MapPin className="h-3.5 w-3.5 shrink-0 text-[#2a5af5]" />
            Rooms for <span className="font-medium text-[#1a1a1a]">{locationName}</span>
          </p>
        : null}

        <div className="flex flex-col gap-2.5 sm:flex-row sm:items-center sm:justify-between">
          <Input
            placeholder="Search rooms…"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className={cn(org.input, "h-8 max-w-sm")}
          />
          <div className="flex flex-wrap items-center gap-2 self-start sm:self-auto">
            {!editorOpen ? <RegisterCreateSkipButton fallbackOffering="stay" /> : null}
            <Button onClick={openCreate} className={cn(org.btnPrimary, "shrink-0")}>
              <Plus className="mr-1.5 h-3.5 w-3.5" />
              Add room
            </Button>
          </div>
        </div>

        {loading ?
          <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3" aria-busy="true" aria-label="Loading rooms">
            {Array.from({ length: 3 }).map((_, idx) => (
              <div key={idx} className="h-44 animate-pulse rounded-lg border border-[#e6eaf0] bg-stone-100" />
            ))}
          </div>
        : filteredRooms.length === 0 ?
          <div className="rounded-lg border border-[#e6eaf0] bg-white px-4 py-12 text-center">
            <BedDouble className="mx-auto mb-3 h-9 w-9 text-[#d0d5dd]" />
            <p className="mb-4 text-[13px] text-[#667085]">
              No rooms at this location yet. Add your first room to get started.
            </p>
            <div className="flex flex-wrap items-center justify-center gap-2">
              <Button onClick={openCreate} className={cn(org.btnPrimary)}>
                <Plus className="mr-1.5 h-3.5 w-3.5" />
                Add room
              </Button>
              <RegisterCreateSkipButton fallbackOffering="stay" />
            </div>
          </div>
        : <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {filteredRooms.map((room) => {
              const todayKey = todayAppointzaIso();
              const activeToday = getActiveStayOnDate(room, todayKey);
              const upcomingStay = !activeToday ? getNextUpcomingStay(room, todayKey) : null;
              return (
              <div
                key={room.id}
                role="button"
                tabIndex={0}
                className="cursor-pointer rounded-lg border border-[#e6eaf0] bg-white p-4 text-left shadow-none transition-colors hover:border-[#cfd8f0] hover:bg-[#fafbff]"
                onClick={() => openEdit(room)}
                onKeyDown={(e) => {
                  if (e.key === "Enter" || e.key === " ") openEdit(room);
                }}
              >
                <RoomPhotos mainPhoto={room.main_photo} gallery={room.gallery_photos} name={roomPhotoName(room)} swipe className="mb-3" />
                <p className="text-[14px] font-semibold text-[#1a1a1a]">Room {room.room_number}</p>
                <p className="mt-0.5 text-[12px] capitalize text-[#667085]">
                  {room.room_name || formatRoomTypeLabel(room.room_type)} · Floor {room.floor_number}
                </p>
                {activeToday?.guest?.name ? (
                  <p className="mt-2 text-[12px] text-[#667085]">
                    Guest: <span className="font-medium text-[#344054]">{activeToday.guest.name}</span>
                  </p>
                ) : upcomingStay?.check_in ? (
                  <p className="mt-2 text-[12px] text-[#98a2b3]">
                    Upcoming stay:{" "}
                    {new Date(`${upcomingStay.check_in.slice(0, 10)}T12:00:00`).toLocaleDateString("en-IN", {
                      day: "numeric",
                      month: "short",
                    })}
                  </p>
                ) : null}
                <p className="mt-2 text-[13px] text-[#344054]">
                  {room.pricing.weekend_price > 0
                    ? `Weekday ${formatAppointzaInr(room.pricing.price_per_night)} · Weekend ${formatAppointzaInr(room.pricing.weekend_price)}/night`
                    : `${formatAppointzaInr(room.pricing.price_per_night)}/night`}{" "}
                  · up to {room.capacity.total_guests} guests
                </p>
                <span className={cn(org.btnOutline, "mt-3 pointer-events-none")}>Edit room</span>
              </div>
              );
            })}
          </div>
        }
        {hasNextPage ? (
          <div className="flex justify-center pt-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isFetchingNextPage}
              onClick={() => void fetchNextPage()}
            >
              {isFetchingNextPage ? (
                <Loader2 className="mr-2 h-3.5 w-3.5 animate-spin" />
              ) : null}
              Load more rooms ({ROOM_PAGE_SIZE})
            </Button>
          </div>
        ) : null}
      </div>

      <ResponsiveEditSheet
        open={editorOpen}
        onOpenChange={setEditorOpen}
        title={editorTitle}
        subtitle="Room master — details, pricing, and amenities."
        errorMessage={saveError || undefined}
        isEdit={draft.id > 0}
        saving={saving}
        deleting={deleting}
        onCancel={closeEditor}
        onDelete={() => void deleteRoom()}
        onSave={() => void saveRoom()}
        saveLabel="Save Room"
        saveDisabled={!validation.isValid}
      >
        <RoomEditorForm
          draft={draft}
          existingRooms={rooms}
          onChange={setDraft}
          onSave={() => void saveRoom()}
          onCancel={closeEditor}
          saving={saving}
          onOpenRoomStatus={onOpenRoomStatus}
          embedded
        />
      </ResponsiveEditSheet>
    </>
  );
}
