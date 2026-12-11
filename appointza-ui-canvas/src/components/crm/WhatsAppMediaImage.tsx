import { useEffect, useState } from "react";
import { ImageOff, Loader2, Maximize2 } from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { WhatsAppCrmService } from "@/services/whatsappCrm.service";

const mediaApi = new WhatsAppCrmService();

interface WhatsAppMediaImageProps {
  messageId: number;
  caption?: string;
  messageType?: string;
}

/**
 * Loads a WhatsApp image via JWT-authenticated backend endpoint so Meta CDN tokens stay
 * hidden and images remain viewable after Meta's temporary URLs expire.
 */
export function WhatsAppMediaImage({ messageId, caption, messageType }: WhatsAppMediaImageProps) {
  const type = (messageType || "image").toLowerCase();
  const isVideo = type === "video";
  const isAudio = type === "audio" || type === "voice";
  const [blobUrl, setBlobUrl] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [failed, setFailed] = useState(false);
  const [lightboxOpen, setLightboxOpen] = useState(false);

  useEffect(() => {
    if (messageId <= 0) {
      setLoading(false);
      setFailed(true);
      return;
    }

    let cancelled = false;
    let createdUrl: string | null = null;
    setLoading(true);
    setFailed(false);

    void mediaApi
      .fetchMessageMediaBlob(messageId)
      .then((blob) => {
        if (cancelled) return;
        createdUrl = URL.createObjectURL(blob);
        setBlobUrl(createdUrl);
        setLoading(false);
      })
      .catch(() => {
        if (cancelled) return;
        setFailed(true);
        setLoading(false);
      });

    return () => {
      cancelled = true;
      if (createdUrl) {
        URL.revokeObjectURL(createdUrl);
      }
    };
  }, [messageId]);

  const cleanCaption =
    caption && caption.trim() && caption.trim().toLowerCase() !== "[image]"
      ? caption.trim()
      : "";

  return (
    <div className="space-y-1.5">
      {loading ? (
        <div className="flex h-40 w-56 items-center justify-center rounded-md bg-black/5 text-xs text-stone-500">
          <Loader2 className="mr-1.5 h-4 w-4 animate-spin" aria-hidden />
          Loading image…
        </div>
      ) : failed || !blobUrl ? (
        <div className="flex h-28 w-56 flex-col items-center justify-center gap-1 rounded-md border border-dashed border-stone-300 bg-black/5 px-3 text-center text-xs text-stone-500">
          <ImageOff className="h-4 w-4" aria-hidden />
          <span>Image unavailable</span>
        </div>
      ) : isAudio ? (
        <audio controls preload="metadata" src={blobUrl} className="max-w-full" aria-label="Voice message">
          <track kind="captions" />
        </audio>
      ) : isVideo ? (
        <video
          controls
          preload="metadata"
          src={blobUrl}
          className="max-h-64 max-w-[min(100%,320px)] rounded-md"
        >
          <track kind="captions" />
        </video>
      ) : type === "document" ? (
        <a
          href={blobUrl}
          download
          className="inline-flex items-center rounded-md border border-stone-300 bg-white px-3 py-2 text-xs font-medium text-stone-700 hover:bg-stone-50"
        >
          Download document
        </a>
      ) : (
        <button
          type="button"
          onClick={() => setLightboxOpen(true)}
          className="group relative block overflow-hidden rounded-md focus:outline-none focus:ring-2 focus:ring-appointza-primary"
          aria-label="Open full-size image"
        >
          <img
            src={blobUrl}
            alt={cleanCaption || "WhatsApp image"}
            className="max-h-64 w-auto max-w-[260px] rounded-md object-cover sm:max-w-[300px]"
          />
          <span className="pointer-events-none absolute bottom-1.5 right-1.5 inline-flex items-center gap-1 rounded bg-black/55 px-1.5 py-0.5 text-[10px] text-white opacity-0 transition group-hover:opacity-100">
            <Maximize2 className="h-3 w-3" aria-hidden />
            View
          </span>
        </button>
      )}

      {cleanCaption ? (
        <p className="whitespace-pre-wrap break-words pr-1 text-[13.5px]">{cleanCaption}</p>
      ) : null}

      {blobUrl ? (
        <Dialog open={lightboxOpen} onOpenChange={setLightboxOpen}>
          <DialogContent className="max-w-3xl p-3 sm:p-4">
            <DialogHeader className="sr-only">
              <DialogTitle>WhatsApp image preview</DialogTitle>
              <DialogDescription>{cleanCaption || "Image attachment"}</DialogDescription>
            </DialogHeader>
            <img
              src={blobUrl}
              alt={cleanCaption || "WhatsApp image preview"}
              className="mx-auto max-h-[80vh] w-auto rounded-md object-contain"
            />
            {cleanCaption ? (
              <p className="pt-1 text-center text-sm text-stone-700">{cleanCaption}</p>
            ) : null}
          </DialogContent>
        </Dialog>
      ) : null}
    </div>
  );
}
