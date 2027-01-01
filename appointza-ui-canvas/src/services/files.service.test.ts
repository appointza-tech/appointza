import { beforeEach, describe, expect, it, vi } from "vitest";
import axios from "axios";
import { FilesService } from "@/services/files.service";

describe("FilesService.upload", () => {
  beforeEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
  });

  it("sends the Authorization Bearer token and returns uploaded file ids without firing session-expired", async () => {
    localStorage.setItem("auth_token", "org-jwt-token");
    const expiredSpy = vi.fn();
    window.addEventListener("appointza:session-expired", expiredSpy);

    const postSpy = vi.spyOn(axios, "post").mockResolvedValue({
      data: { item: [321], error: null },
    });

    const service = new FilesService();
    const file = new File([new Uint8Array([1, 2, 3])], "banner.png", { type: "image/png" });
    const ids = await service.upload([file]);

    window.removeEventListener("appointza:session-expired", expiredSpy);

    expect(ids).toEqual([321]);
    expect(expiredSpy).not.toHaveBeenCalled();
    expect(postSpy).toHaveBeenCalledTimes(1);
    const [, body, config] = postSpy.mock.calls[0];
    expect(body).toBeInstanceOf(FormData);
    expect((config as { headers: Record<string, string> }).headers.Authorization).toBe(
      "Bearer org-jwt-token",
    );
    expect((config as { headers: Record<string, string> }).headers["Content-Type"]).toBeUndefined();
  });
});
