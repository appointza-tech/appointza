export const MAX_IMAGE_UPLOAD_BYTES = 5 * 1024 * 1024;
const INITIAL_MAX_EDGE = 2560;
const MIN_MAX_EDGE = 320;
const QUALITY_STEPS = [0.85, 0.75, 0.65, 0.5];
const DIMENSION_SCALE_STEP = 0.75;

function replaceFileExtension(name: string, ext: string): string {
  const trimmed = (name || "image").trim();
  const base = trimmed.replace(/\.[^.\/\\]+$/, "");
  return (base || "image") + "." + ext;
}

function isCompressibleImage(file: File): boolean {
  const type = (file.type || "").toLowerCase();
  if (!type.startsWith("image/")) return false;
  if (type === "image/svg+xml" || type === "image/gif") return false;
  return true;
}

interface DecodedSource {
  width: number;
  height: number;
  draw: (ctx: CanvasRenderingContext2D, w: number, h: number) => void;
  close: () => void;
}

async function decodeImageFile(file: File): Promise<DecodedSource> {
  if (typeof createImageBitmap === "function") {
    try {
      const bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
      return {
        width: bitmap.width,
        height: bitmap.height,
        draw: (ctx, w, h) => ctx.drawImage(bitmap, 0, 0, w, h),
        close: () => {
          if (typeof bitmap.close === "function") bitmap.close();
        },
      };
    } catch {
      // Fall through to HTMLImageElement fallback
    }
  }

  return new Promise<DecodedSource>((resolve, reject) => {
    const url = URL.createObjectURL(file);
    const img = new Image();
    img.onload = () => {
      resolve({
        width: img.naturalWidth || img.width,
        height: img.naturalHeight || img.height,
        draw: (ctx, w, h) => ctx.drawImage(img, 0, 0, w, h),
        close: () => URL.revokeObjectURL(url),
      });
    };
    img.onerror = () => {
      URL.revokeObjectURL(url);
      reject(new Error("Failed to decode image for compression."));
    };
    img.src = url;
  });
}

function canvasHasTransparency(ctx: CanvasRenderingContext2D, width: number, height: number): boolean {
  try {
    const data = ctx.getImageData(0, 0, width, height).data;
    for (let i = 3; i < data.length; i += 4) {
      if (data[i] < 255) return true;
    }
    return false;
  } catch {
    return false;
  }
}

function canvasToBlob(canvas: HTMLCanvasElement, mimeType: string, quality: number): Promise<Blob | null> {
  return new Promise((resolve) => {
    canvas.toBlob((blob) => resolve(blob), mimeType, quality);
  });
}

/**
 * Automatically compresses raster images larger than maxBytes (default 5 MB)
 * using canvas downscaling + quality stepping. Non-images, SVGs, GIFs, and
 * files already <= maxBytes are returned unchanged.
 */
export async function compressImageToMaxBytes(
  file: File,
  maxBytes: number = MAX_IMAGE_UPLOAD_BYTES,
): Promise<File> {
  if (!file || !isCompressibleImage(file) || file.size <= maxBytes) {
    return file;
  }

  if (typeof document === "undefined") {
    return file;
  }

  const decoded = await decodeImageFile(file);
  try {
    const srcW = Math.max(1, decoded.width);
    const srcH = Math.max(1, decoded.height);
    const longEdge = Math.max(srcW, srcH);

    let scale = longEdge > INITIAL_MAX_EDGE ? INITIAL_MAX_EDGE / longEdge : 1;
    let targetW = Math.max(1, Math.round(srcW * scale));
    let targetH = Math.max(1, Math.round(srcH * scale));

    const canvas = document.createElement("canvas");
    canvas.width = targetW;
    canvas.height = targetH;
    const ctx = canvas.getContext("2d");
    if (!ctx) return file;

    decoded.draw(ctx, targetW, targetH);

    const isPng = file.type.toLowerCase() === "image/png";
    const preserveAlpha = isPng && canvasHasTransparency(ctx, targetW, targetH);
    const mimeType = preserveAlpha ? "image/webp" : "image/jpeg";
    const ext = preserveAlpha ? "webp" : "jpg";

    let bestBlob: Blob | null = null;

    while (true) {
      if (canvas.width !== targetW || canvas.height !== targetH) {
        canvas.width = targetW;
        canvas.height = targetH;
        const nextCtx = canvas.getContext("2d");
        if (!nextCtx) break;
        if (!preserveAlpha) {
          nextCtx.fillStyle = "#ffffff";
          nextCtx.fillRect(0, 0, targetW, targetH);
        }
        decoded.draw(nextCtx, targetW, targetH);
      } else if (!preserveAlpha) {
        ctx.globalCompositeOperation = "destination-over";
        ctx.fillStyle = "#ffffff";
        ctx.fillRect(0, 0, targetW, targetH);
        ctx.globalCompositeOperation = "source-over";
      }

      for (const quality of QUALITY_STEPS) {
        const blob = await canvasToBlob(canvas, mimeType, quality);
        if (!blob) continue;
        if (!bestBlob || blob.size < bestBlob.size) {
          bestBlob = blob;
        }
        if (blob.size <= maxBytes) {
          return new File([blob], replaceFileExtension(file.name, ext), {
            type: mimeType,
            lastModified: file.lastModified,
          });
        }
      }

      const currentLong = Math.max(targetW, targetH);
      if (currentLong <= MIN_MAX_EDGE) {
        break;
      }
      scale *= DIMENSION_SCALE_STEP;
      targetW = Math.max(1, Math.round(srcW * scale));
      targetH = Math.max(1, Math.round(srcH * scale));
      if (Math.max(targetW, targetH) < MIN_MAX_EDGE) {
        const minScale = MIN_MAX_EDGE / longEdge;
        targetW = Math.max(1, Math.round(srcW * minScale));
        targetH = Math.max(1, Math.round(srcH * minScale));
      }
    }

    if (bestBlob && bestBlob.size < file.size) {
      return new File([bestBlob], replaceFileExtension(file.name, ext), {
        type: mimeType,
        lastModified: file.lastModified,
      });
    }
    return file;
  } finally {
    decoded.close();
  }
}

export async function compressImagesToMaxBytes(
  files: File[],
  maxBytes: number = MAX_IMAGE_UPLOAD_BYTES,
): Promise<File[]> {
  return Promise.all(files.map((file) => compressImageToMaxBytes(file, maxBytes)));
}
