import { useState } from "react";
import { BedDouble, ChevronLeft, ChevronRight } from "lucide-react";
import { cn } from "@/lib/utils";
import { collectRoomPhotos, roomPhotoUrl, type RoomPhotoSize } from "@/utils/roomPhotos.util";

type RoomPhotosProps = {
  mainPhoto?: string | null;
  gallery?: readonly string[] | null;
  name: string;
  /** thumb: small server-resized image for lists. detail: larger image. */
  size?: RoomPhotoSize;
  /** Show a swipeable strip of all photos. */
  swipe?: boolean;
  className?: string;
};

const frameStyle = { aspectRatio: "4 / 3" } as const;

function Photo({ src, name }: { src: string; name: string }) {
  const [failedSrc, setFailedSrc] = useState("");
  if (!src || failedSrc === src) {
    return (
      <div
        role="img"
        aria-label={name}
        style={frameStyle}
        className="flex h-full w-full items-center justify-center rounded-md bg-stone-100 text-stone-400"
        data-testid="room-photo-placeholder"
      >
        <BedDouble className="h-8 w-8" aria-hidden="true" />
      </div>
    );
  }
  return (
    <img
      src={src}
      alt={name}
      loading="lazy"
      decoding="async"
      style={frameStyle}
      className="block h-full w-full rounded-md bg-stone-100 object-cover"
      onError={() => setFailedSrc(src)}
    />
  );
}

export function RoomPhotos({ mainPhoto, gallery, name, size = "thumb", swipe = false, className }: RoomPhotosProps) {
  const [index, setIndex] = useState(0);
  const urls = collectRoomPhotos(mainPhoto, gallery)
    .map((photo) => roomPhotoUrl(photo, size))
    .filter(Boolean);
  const current = Math.min(index, Math.max(urls.length - 1, 0));

  if (!swipe || urls.length <= 1) {
    return (
      <div className={cn("relative w-full shrink-0 overflow-hidden rounded-md bg-stone-100", className)} style={frameStyle}>
        <Photo src={urls[current] ?? ""} name={name} />
      </div>
    );
  }

  return (
    <div
      className={cn("relative w-full shrink-0 overflow-hidden rounded-md bg-stone-100", className)}
      style={frameStyle}
      onClick={(e) => e.stopPropagation()}
      onKeyDown={(e) => e.stopPropagation()}
    >
      <div
        className="flex h-full w-full snap-x snap-mandatory overflow-x-auto"
        onScroll={(e) => {
          const el = e.currentTarget;
          if (el.clientWidth > 0) setIndex(Math.round(el.scrollLeft / el.clientWidth));
        }}
        aria-label={name}
        role="region"
      >
        {urls.map((url) => (
          <div key={url} className="h-full w-full shrink-0 snap-start">
            <Photo src={url} name={name} />
          </div>
        ))}
      </div>
      <button
        type="button"
        aria-label="Previous photo"
        className="absolute left-1.5 top-1/2 flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-full bg-white/90 text-stone-700 shadow"
        onClick={(e) => {
          const strip = e.currentTarget.parentElement?.querySelector<HTMLElement>("[role='region']");
          if (strip) strip.scrollLeft = Math.max(0, current - 1) * strip.clientWidth;
        }}
      >
        <ChevronLeft className="h-4 w-4" />
      </button>
      <button
        type="button"
        aria-label="Next photo"
        className="absolute right-1.5 top-1/2 flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-full bg-white/90 text-stone-700 shadow"
        onClick={(e) => {
          const strip = e.currentTarget.parentElement?.querySelector<HTMLElement>("[role='region']");
          if (strip) strip.scrollLeft = Math.min(urls.length - 1, current + 1) * strip.clientWidth;
        }}
      >
        <ChevronRight className="h-4 w-4" />
      </button>
      <span className="absolute bottom-1.5 right-1.5 rounded bg-black/60 px-1.5 py-0.5 text-[11px] text-white">
        {current + 1} / {urls.length}
      </span>
    </div>
  );
}
