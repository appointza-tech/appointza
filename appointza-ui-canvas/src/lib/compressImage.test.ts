import { describe, it, expect, vi, afterEach } from "vitest";
import { compressImageToMaxBytes, MAX_IMAGE_UPLOAD_BYTES } from "./compressImage";

function makeFakeFile(sizeBytes: number, name: string, type: string): File {
  const file = new File(["x"], name, { type });
  Object.defineProperty(file, "size", { value: sizeBytes });
  return file;
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe("compressImageToMaxBytes", () => {
  it("returns non-image files unchanged", async () => {
    const pdf = makeFakeFile(8 * 1024 * 1024, "brochure.pdf", "application/pdf");
    const result = await compressImageToMaxBytes(pdf);
    expect(result).toBe(pdf);
  });

  it("returns SVG and GIF images unchanged even when larger than 5 MB", async () => {
    const svg = makeFakeFile(6 * 1024 * 1024, "logo.svg", "image/svg+xml");
    const gif = makeFakeFile(6 * 1024 * 1024, "anim.gif", "image/gif");
    expect(await compressImageToMaxBytes(svg)).toBe(svg);
    expect(await compressImageToMaxBytes(gif)).toBe(gif);
  });

  it("returns images <= 5 MB unchanged", async () => {
    const small = makeFakeFile(2 * 1024 * 1024, "room.jpg", "image/jpeg");
    const exact = makeFakeFile(MAX_IMAGE_UPLOAD_BYTES, "exact.png", "image/png");
    expect(await compressImageToMaxBytes(small)).toBe(small);
    expect(await compressImageToMaxBytes(exact)).toBe(exact);
  });

  it("downscales and compresses a large JPEG (> 5 MB) to <= 5 MB", async () => {
    const largeJpeg = makeFakeFile(12 * 1024 * 1024, "photo.HEIC.jpeg", "image/jpeg");

    const closeMock = vi.fn();
    vi.stubGlobal(
      "createImageBitmap",
      vi.fn().mockResolvedValue({ width: 5120, height: 3840, close: closeMock }),
    );

    const drawImage = vi.fn();
    const fillRect = vi.fn();
    vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue({
      drawImage,
      fillRect,
      fillStyle: "#ffffff",
      globalCompositeOperation: "source-over",
      getImageData: () => ({ data: new Uint8ClampedArray([255, 255, 255, 255]) }),
    } as unknown as CanvasRenderingContext2D);

    vi.spyOn(HTMLCanvasElement.prototype, "toBlob").mockImplementation((cb, mime, quality) => {
      // Simulate quality 0.85 still being > 5 MB and 0.75 fitting under 5 MB
      const bytes = (quality ?? 0.85) > 0.8 ? 6 * 1024 * 1024 : 2.2 * 1024 * 1024;
      const blob = new Blob(["compressed"], { type: mime || "image/jpeg" });
      Object.defineProperty(blob, "size", { value: bytes });
      cb(blob);
    });

    const out = await compressImageToMaxBytes(largeJpeg);
    expect(out).not.toBe(largeJpeg);
    expect(out.size).toBeLessThanOrEqual(MAX_IMAGE_UPLOAD_BYTES);
    expect(out.type).toBe("image/jpeg");
    expect(out.name).toBe("photo.HEIC.jpg");
    expect(closeMock).toHaveBeenCalledTimes(1);
    expect(drawImage).toHaveBeenCalled();
  });

  it("re-encodes a large transparent PNG to WebP <= 5 MB preserving transparency", async () => {
    const largePng = makeFakeFile(9 * 1024 * 1024, "brand-logo.png", "image/png");

    vi.stubGlobal(
      "createImageBitmap",
      vi.fn().mockResolvedValue({ width: 3000, height: 2000, close: vi.fn() }),
    );

    vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue({
      drawImage: vi.fn(),
      fillRect: vi.fn(),
      getImageData: () => ({ data: new Uint8ClampedArray([0, 0, 0, 128]) }), // alpha < 255
    } as unknown as CanvasRenderingContext2D);

    vi.spyOn(HTMLCanvasElement.prototype, "toBlob").mockImplementation((cb, mime) => {
      const blob = new Blob(["webp-bytes"], { type: mime || "image/webp" });
      Object.defineProperty(blob, "size", { value: 1.5 * 1024 * 1024 });
      cb(blob);
    });

    const out = await compressImageToMaxBytes(largePng);
    expect(out.size).toBeLessThanOrEqual(MAX_IMAGE_UPLOAD_BYTES);
    expect(out.type).toBe("image/webp");
    expect(out.name).toBe("brand-logo.webp");
  });
});
