import { useCallback, useEffect, useMemo, useState } from "react";
import {
  ArrowDown,
  ArrowUp,
  Landmark,
  Loader2,
  MapPin,
  Mountain,
  Bus,
  TrainFront,
  Plane,
  Hospital,
  UtensilsCrossed,
  Coffee,
  ShoppingBag,
  Banknote,
  Waves,
  Pencil,
  Plus,
  Trash2,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { Switch } from "@/components/ui/switch";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { ResponsiveEditSheet } from "@/components/organization/ResponsiveEditSheet";
import { OrgImageAssetField } from "@/components/organization/OrgImageAssetField";
import { useOrgTemplateAssets } from "@/contexts/OrgTemplateAssetsContext";
import { useToast } from "@/hooks/use-toast";
import { cn } from "@/lib/utils";
import {
  NEARBY_PLACE_CATEGORIES,
  NEARBY_PLACE_CATEGORY_LABELS,
  NearbyPlace,
  NearbyPlaceCategory,
  NearbyPlaceSaveReq,
  groupNearbyPlacesByCategory,
} from "@/models/nearbyPlace.model";
import { nearbyPlaceService } from "@/services/nearbyPlace.service";

type IconType = typeof MapPin;

export const NEARBY_PLACE_CATEGORY_ICONS: Record<NearbyPlaceCategory, IconType> = {
  attraction: Mountain,
  temple: Landmark,
  beach: Waves,
  restaurant: UtensilsCrossed,
  cafe: Coffee,
  shopping: ShoppingBag,
  bus_stand: Bus,
  railway_station: TrainFront,
  airport: Plane,
  hospital: Hospital,
  atm: Banknote,
  other: MapPin,
};

type Draft = NearbyPlaceSaveReq & { distance_km_text: string };

function emptyDraft(locationId: number): Draft {
  return {
    id: 0,
    organisationlocationid: locationId,
    name: "",
    category: "attraction",
    distance_text: "",
    distance_km: null,
    distance_km_text: "",
    travel_time_text: "",
    note: "",
    image_url: "",
    is_visible: true,
  };
}

function draftFromPlace(place: NearbyPlace): Draft {
  return {
    id: place.id,
    organisationlocationid: place.organisationlocationid,
    name: place.name,
    category: place.category,
    distance_text: place.distance_text,
    distance_km: place.distance_km,
    distance_km_text: place.distance_km == null ? "" : String(place.distance_km),
    travel_time_text: place.travel_time_text ?? "",
    note: place.note ?? "",
    image_url: place.image_url ?? "",
    is_visible: place.is_visible,
  };
}

function parseAssetIdFromImageUrl(imageUrl: string | null | undefined): number[] {
  const raw = (imageUrl || "").trim();
  if (!raw) return [];
  if (/^\d+$/.test(raw)) {
    const id = Number(raw);
    return id > 0 ? [id] : [];
  }
  const match = /[?&]id=(\d+)/i.exec(raw);
  if (match) {
    const id = Number(match[1]);
    return id > 0 ? [id] : [];
  }
  return [];
}

function errorText(error: unknown, fallback: string): string {
  return error instanceof Error && error.message ? error.message : fallback;
}

/** Admin: nearby places for the selected stay location. Owner types every place by hand. */
export function NearbyPlacesLocationPanel({
  locationId,
  locationLabel,
}: {
  locationId: number;
  locationLabel?: string;
}) {
  const { toast } = useToast();
  const { getImageUrl } = useOrgTemplateAssets();
  const [places, setPlaces] = useState<NearbyPlace[]>([]);
  const [loading, setLoading] = useState(false);
  const [busyId, setBusyId] = useState(0);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState("");
  const [deleteTarget, setDeleteTarget] = useState<NearbyPlace | null>(null);
  const [deleting, setDeleting] = useState(false);

  const load = useCallback(async () => {
    if (locationId <= 0) {
      setPlaces([]);
      return;
    }
    setLoading(true);
    try {
      setPlaces(await nearbyPlaceService.select(locationId));
    } catch (error) {
      toast({
        title: "Could not load nearby places",
        description: errorText(error, "Please try again."),
        variant: "destructive",
      });
    } finally {
      setLoading(false);
    }
  }, [locationId, toast]);

  useEffect(() => {
    void load();
  }, [load]);

  const groups = useMemo(() => groupNearbyPlacesByCategory(places), [places]);
  const orderIndex = useMemo(() => new Map(places.map((p, i) => [p.id, i])), [places]);

  const move = async (place: NearbyPlace, direction: -1 | 1) => {
    const index = orderIndex.get(place.id) ?? -1;
    const target = index + direction;
    if (index < 0 || target < 0 || target >= places.length) return;
    const ids = places.map((p) => p.id);
    [ids[index], ids[target]] = [ids[target], ids[index]];
    setBusyId(place.id);
    try {
      setPlaces(await nearbyPlaceService.reorder(locationId, ids));
    } catch (error) {
      toast({ title: "Could not reorder", description: errorText(error, "Please try again."), variant: "destructive" });
    } finally {
      setBusyId(0);
    }
  };

  const toggleVisible = async (place: NearbyPlace, visible: boolean) => {
    setBusyId(place.id);
    try {
      setPlaces(await nearbyPlaceService.setVisibility(place.id, visible));
    } catch (error) {
      toast({ title: "Could not update", description: errorText(error, "Please try again."), variant: "destructive" });
    } finally {
      setBusyId(0);
    }
  };

  const save = async () => {
    if (!draft) return;
    const name = draft.name.trim();
    if (!name) {
      setFormError("Enter the place name.");
      return;
    }
    let distanceKm: number | null = null;
    if (draft.distance_km_text.trim()) {
      const parsed = Number(draft.distance_km_text.trim());
      if (!Number.isFinite(parsed) || parsed < 0) {
        setFormError("Distance in km must be a number, for example 2.5.");
        return;
      }
      distanceKm = parsed;
    }
    setSaving(true);
    setFormError("");
    try {
      const distanceText =
        draft.distance_text.trim() || (distanceKm != null ? `${distanceKm} km` : "");
      setPlaces(
        await nearbyPlaceService.save({
          id: draft.id,
          organisationlocationid: locationId,
          name,
          category: draft.category,
          distance_text: distanceText,
          distance_km: distanceKm,
          travel_time_text: draft.travel_time_text.trim(),
          note: draft.note.trim(),
          image_url: (draft.image_url || "").trim(),
          is_visible: draft.is_visible,
        }),
      );
      setDraft(null);
      toast({ title: "Saved", description: "Nearby places updated." });
    } catch (error) {
      setFormError(errorText(error, "Could not save the nearby place."));
    } finally {
      setSaving(false);
    }
  };

  const confirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      setPlaces(await nearbyPlaceService.remove(deleteTarget.id));
      setDeleteTarget(null);
      toast({ title: "Deleted", description: "Nearby place removed." });
    } catch (error) {
      toast({ title: "Could not delete", description: errorText(error, "Please try again."), variant: "destructive" });
    } finally {
      setDeleting(false);
    }
  };

  if (locationId <= 0) {
    return (
      <p className="rounded-xl border border-dashed border-[#e6eaf0] bg-white px-4 py-8 text-center text-[13px] text-[#667085]">
        Select a location to manage its nearby places.
      </p>
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <p className="text-[13px] text-[#667085]">
          Places near {locationLabel?.trim() || "this location"} that guests see under "What's nearby" on the stay
          booking page and your website. Type each place yourself.
        </p>
        <Button type="button" className="h-9 shrink-0 gap-1.5" onClick={() => { setFormError(""); setDraft(emptyDraft(locationId)); }}>
          <Plus className="h-4 w-4" />
          Add nearby place
        </Button>
      </div>

      {loading ? (
        <div className="flex items-center gap-2 py-8 text-sm text-[#667085]">
          <Loader2 className="h-4 w-4 animate-spin" /> Loading nearby places…
        </div>
      ) : places.length === 0 ? (
        <div className="rounded-xl border border-dashed border-[#e6eaf0] bg-white px-4 py-10 text-center text-[13px] text-[#667085]">
          No nearby places yet. Tap "Add nearby place" to add attractions, stations, hospitals and more.
        </div>
      ) : (
        <div className="space-y-4">
          {groups.map((group) => {
            const Icon = NEARBY_PLACE_CATEGORY_ICONS[group.category];
            return (
              <section key={group.category} className="space-y-2">
                <h3 className="flex items-center gap-1.5 text-[13px] font-semibold text-[#344054]">
                  <Icon className="h-4 w-4 text-[#528ff0]" />
                  {group.label}
                  <span className="font-normal text-[#98a2b3]">({group.items.length})</span>
                </h3>
                <ul className="space-y-2">
                  {group.items.map((place) => {
                    const index = orderIndex.get(place.id) ?? 0;
                    const busy = busyId === place.id;
                    const meta = [place.distance_text, place.travel_time_text].filter(Boolean).join(" · ");
                    const imageIds = parseAssetIdFromImageUrl(place.image_url);
                    const thumbSrc =
                      imageIds[0]
                        ? getImageUrl(imageIds[0])
                        : (place.image_url || "").trim();
                    return (
                      <li
                        key={place.id}
                        className={cn(
                          "rounded-xl border border-[#e6eaf0] bg-white p-3",
                          !place.is_visible && "opacity-70",
                        )}
                      >
                        <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
                          <div className="flex min-w-0 flex-1 items-start gap-3">
                            {thumbSrc ? (
                              <img
                                src={thumbSrc}
                                alt={place.name}
                                className="h-12 w-12 shrink-0 rounded-lg border border-[#e6eaf0] object-cover"
                              />
                            ) : null}
                            <div className="min-w-0 flex-1">
                              <div className="flex flex-wrap items-center gap-2">
                                <span className="text-[14px] font-semibold text-[#1a1a1a]">{place.name}</span>
                                {!place.is_visible ? (
                                  <span className="rounded-full bg-[#f2f4f7] px-2 py-0.5 text-[11px] text-[#667085]">Hidden</span>
                                ) : null}
                              </div>
                              {meta ? <p className="mt-0.5 text-[12px] text-[#667085]">{meta}</p> : null}
                              {place.note ? <p className="mt-0.5 text-[12px] text-[#475467]">{place.note}</p> : null}
                            </div>
                          </div>
                          <div className="flex flex-wrap items-center gap-1.5">
                            <label className="mr-1 flex items-center gap-1.5 text-[12px] text-[#667085]">
                              <Switch
                                checked={place.is_visible}
                                disabled={busy}
                                onCheckedChange={(checked) => void toggleVisible(place, checked === true)}
                                aria-label={`Show ${place.name} to guests`}
                              />
                              Show
                            </label>
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8"
                              disabled={busy || index === 0}
                              onClick={() => void move(place, -1)}
                              aria-label={`Move ${place.name} up`}
                            >
                              <ArrowUp className="h-4 w-4" />
                            </Button>
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8"
                              disabled={busy || index === places.length - 1}
                              onClick={() => void move(place, 1)}
                              aria-label={`Move ${place.name} down`}
                            >
                              <ArrowDown className="h-4 w-4" />
                            </Button>
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8"
                              onClick={() => { setFormError(""); setDraft(draftFromPlace(place)); }}
                              aria-label={`Edit ${place.name}`}
                            >
                              <Pencil className="h-4 w-4" />
                            </Button>
                            <Button
                              type="button"
                              variant="outline"
                              size="icon"
                              className="h-8 w-8 text-red-600"
                              onClick={() => setDeleteTarget(place)}
                              aria-label={`Delete ${place.name}`}
                            >
                              <Trash2 className="h-4 w-4" />
                            </Button>
                          </div>
                        </div>
                      </li>
                    );
                  })}
                </ul>
              </section>
            );
          })}
        </div>
      )}

      {draft ? (
        <ResponsiveEditSheet
          open
          onOpenChange={() => undefined}
          title={draft.id > 0 ? "Edit nearby place" : "Add nearby place"}
          subtitle="Shown to guests under What's nearby."
          isEdit={draft.id > 0}
          saving={saving}
          errorMessage={formError || undefined}
          onCancel={() => setDraft(null)}
          onSave={() => void save()}
          saveLabel="Save place"
        >
          <div className="space-y-4 rounded-xl border border-[#e6eaf0] bg-white p-4">
            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="nearby-name">Name</Label>
                <Input
                  id="nearby-name"
                  value={draft.name}
                  maxLength={200}
                  placeholder="e.g. Panruti Bus Stand"
                  onChange={(e) => setDraft({ ...draft, name: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label>Category</Label>
                <Select
                  value={draft.category}
                  onValueChange={(value) => {
                    const category = NEARBY_PLACE_CATEGORIES.find((c) => c === value);
                    if (category) setDraft({ ...draft, category });
                  }}
                >
                  <SelectTrigger>
                    <SelectValue placeholder="Choose a category" />
                  </SelectTrigger>
                  <SelectContent>
                    {NEARBY_PLACE_CATEGORIES.map((category) => (
                      <SelectItem key={category} value={category}>
                        {NEARBY_PLACE_CATEGORY_LABELS[category]}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </div>
            <div className="grid gap-3 sm:grid-cols-3">
              <div className="space-y-1.5">
                <Label htmlFor="nearby-distance">Distance</Label>
                <Input
                  id="nearby-distance"
                  value={draft.distance_text}
                  maxLength={80}
                  placeholder="e.g. 2 km or 500 m"
                  onChange={(e) => setDraft({ ...draft, distance_text: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="nearby-distance-km">Distance in km (optional)</Label>
                <Input
                  id="nearby-distance-km"
                  inputMode="decimal"
                  value={draft.distance_km_text}
                  placeholder="2"
                  onChange={(e) => setDraft({ ...draft, distance_km_text: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="nearby-travel">Travel time (optional)</Label>
                <Input
                  id="nearby-travel"
                  value={draft.travel_time_text}
                  maxLength={80}
                  placeholder="e.g. 5 min drive"
                  onChange={(e) => setDraft({ ...draft, travel_time_text: e.target.value })}
                />
              </div>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="nearby-note">Note (optional)</Label>
              <Textarea
                id="nearby-note"
                value={draft.note}
                maxLength={500}
                rows={2}
                placeholder="Short note for guests"
                onChange={(e) => setDraft({ ...draft, note: e.target.value })}
              />
            </div>
            <OrgImageAssetField
              label="Image (optional)"
              description="Choose or upload a photo from your Assets library."
              multiple={false}
              imageIds={parseAssetIdFromImageUrl(draft.image_url)}
              onChange={(ids) =>
                setDraft({
                  ...draft,
                  image_url: ids[0] ? `/api/Files/Get?id=${ids[0]}` : "",
                })
              }
            />
            <label className="flex items-center gap-2 text-sm">
              <Switch
                checked={draft.is_visible}
                onCheckedChange={(checked) => setDraft({ ...draft, is_visible: checked === true })}
              />
              Show this place to guests
            </label>
          </div>
        </ResponsiveEditSheet>
      ) : null}

      <AlertDialog open={deleteTarget != null} onOpenChange={(open) => !open && setDeleteTarget(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete nearby place?</AlertDialogTitle>
            <AlertDialogDescription>
              {deleteTarget ? `"${deleteTarget.name}" will be removed from your stay pages.` : ""}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={deleting}>Cancel</AlertDialogCancel>
            <AlertDialogAction
              disabled={deleting}
              onClick={(e) => {
                e.preventDefault();
                void confirmDelete();
              }}
            >
              {deleting ? "Deleting…" : "Delete"}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
