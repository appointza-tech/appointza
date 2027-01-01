import { useEffect, useRef, useState } from "react";
import { MapPin } from "lucide-react";
import { track } from "@/lib/analytics";
import { cn } from "@/lib/utils";
import {
  PublicNearbyPlace,
  groupNearbyPlacesByCategory,
  parseNearbyPlaceList,
  parsePublicNearbyPlace,
} from "@/models/nearbyPlace.model";
import { nearbyPlaceService } from "@/services/nearbyPlace.service";
import { NEARBY_PLACE_CATEGORY_ICONS } from "@/components/organization/NearbyPlacesLocationPanel";

function formatNearbyMeta(value: string | null | undefined, unit: "km" | "min"): string {
  const text = (value || "").trim();
  if (!text) return "";
  if (/[a-zA-Z]/.test(text)) return text;
  if (/^\d+(\.\d+)?$/.test(text)) return `${text} ${unit}`;
  return text;
}

/**
 * Public "What's nearby" for a stay location. Hidden when the owner has not added
 * any visible places. Sends nearby_places_viewed once per location (no PII).
 */
export function NearbyPlacesSection({
  organisationId,
  locationId,
  source,
  className,
  hidden = false,
  legacyPlaces,
}: {
  organisationId: number;
  locationId: number;
  source: "stay_booking" | "room_details";
  className?: string;
  /** Skip rendering (e.g. when the room details view already shows it). */
  hidden?: boolean;
  legacyPlaces?: unknown;
}) {
  const [places, setPlaces] = useState<PublicNearbyPlace[]>([]);
  const trackedFor = useRef(0);

  useEffect(() => {
    let cancelled = false;
    if (locationId <= 0 || hidden) {
      setPlaces([]);
      return;
    }
    nearbyPlaceService
      .selectPublic(locationId, organisationId)
      .then((items) => {
        if (!cancelled) setPlaces(items);
      })
      .catch(() => {
        if (!cancelled) setPlaces([]);
      });
    return () => {
      cancelled = true;
    };
  }, [locationId, organisationId, hidden]);

  useEffect(() => {
    if (places.length === 0 || trackedFor.current === locationId) return;
    trackedFor.current = locationId;
    track("nearby_places_viewed", {
      org_id: organisationId > 0 ? organisationId : undefined,
      location_id: locationId,
      count: places.length,
      source,
    });
  }, [places.length, locationId, organisationId, source]);

  const displayed = places.length > 0
    ? places
    : parseNearbyPlaceList(legacyPlaces, parsePublicNearbyPlace);
  if (hidden || displayed.length === 0) return null;

  const groups = groupNearbyPlacesByCategory(displayed);

  return (
    <section
      aria-labelledby={`nearby-places-${source}`}
      className={cn("rounded-xl border bg-white p-4", className)}
      data-testid="nearby-places-section"
    >
      <h2 id={`nearby-places-${source}`} className="flex items-center gap-2 text-base font-semibold text-stone-900">
        <MapPin className="h-4 w-4 text-orange-500" />
        What's nearby
      </h2>
      <div className="mt-3 space-y-4">
        {groups.map((group) => {
          const Icon = NEARBY_PLACE_CATEGORY_ICONS[group.category];
          return (
            <div key={group.category}>
              <h3 className="flex items-center gap-1.5 text-sm font-medium text-stone-700">
                <Icon className="h-4 w-4 text-stone-500" />
                {group.label}
              </h3>
              <ul className="mt-2 grid gap-2 sm:grid-cols-2">
                {group.items.map((place) => {
                  const distance = formatNearbyMeta(place.distance_text, "km");
                  const travel = formatNearbyMeta(place.travel_time_text, "min");
                  const meta = [distance, travel].filter(Boolean).join(" · ");
                  return (
                    <li key={place.id || place.name} className="flex gap-3 rounded-lg border bg-stone-50 px-3 py-2">
                      {place.image_url ? (
                        <img
                          src={place.image_url}
                          alt=""
                          className="h-14 w-14 shrink-0 rounded-md object-cover"
                        />
                      ) : null}
                      <div>
                      <p className="text-sm font-medium text-stone-900">{place.name}</p>
                      {meta ? <p className="text-xs text-stone-500">{meta}</p> : null}
                      {place.note ? <p className="mt-0.5 text-xs text-stone-600">{place.note}</p> : null}
                      </div>
                    </li>
                  );
                })}
              </ul>
            </div>
          );
        })}
      </div>
    </section>
  );
}
