import { beforeEach, describe, expect, it, vi } from "vitest";
import { normalizeAppPasswordInput } from "@/components/crm/EmailMarketingExtras";
import { messageBody, upsertMessage } from "@/utils/whatsappInbox.util";
import type { WhatsAppMessageDto } from "@/models/whatsappCrm.model";

const { getMock, postMock, patchMock, axiosGetMock } = vi.hoisted(() => ({
  getMock: vi.fn(),
  postMock: vi.fn(),
  patchMock: vi.fn(),
  axiosGetMock: vi.fn(),
}));

vi.mock("axios", () => ({
  default: {
    get: axiosGetMock,
  },
}));

vi.mock("@/utils/axioshelper.utils", () => ({
  AxiosHelperUtils: class {
    get = getMock;
    post = postMock;
    patch = patchMock;
  },
}));

vi.mock("@/utils/authSession.util", () => ({
  getAuthToken: () => "jwt-token-test",
}));

vi.mock("@/utils/environment", () => ({
  environment: { baseurl: "http://api.test" },
}));

describe("EmailCampaignService + App code helpers", () => {
  beforeEach(() => {
    getMock.mockReset();
    postMock.mockReset();
    patchMock.mockReset();
    axiosGetMock.mockReset();
  });

  it("normalizes Gmail and Workspace 16-char app codes by stripping spaces", () => {
    expect(normalizeAppPasswordInput("gmail", "abcd efgh ijkl mnop")).toBe("abcdefghijklmnop");
    expect(normalizeAppPasswordInput("google_workspace", "  ab12 cd34  ")).toBe("ab12cd34");
    expect(normalizeAppPasswordInput("smtp", " pass word ")).toBe("pass word");
  });

  it("loads email connection status, verifies connection, and replies to a message", async () => {
    const { EmailCampaignService } = await import("@/services/emailCampaign.service");
    const svc = new EmailCampaignService();

    getMock.mockResolvedValueOnce({
      item: {
        connected: true,
        integration_id: 5,
        connection_name: "Appointza",
        email_provider: "gmail",
        email_address: "desk@clinic.com",
        sender_name: "Clinic Desk",
        reply_to: "desk@clinic.com",
        smtp_host: "smtp.gmail.com",
        smtp_port: 587,
        has_smtp_password: true,
      },
    });
    const status = await svc.getConnectionStatus();
    expect(status.connected).toBe(true);
    expect(status.connection_name).toBe("Appointza");
    expect(getMock).toHaveBeenCalledWith("http://api.test/api/crm/email/campaigns/connection-status");

    postMock.mockResolvedValueOnce({
      item: { success: true, smtp_ok: true, imap_ok: true, message: "Verified" },
    });
    const verify = await svc.verifyConnection();
    expect(verify.smtp_ok).toBe(true);
    expect(postMock).toHaveBeenCalledWith(
      "http://api.test/api/crm/email/campaigns/verify-connection",
      {},
    );

    postMock.mockResolvedValueOnce({
      item: {
        id: 88,
        direction: "outbound",
        from_address: "desk@clinic.com",
        to_address: "patient@example.com",
        subject: "Re: Booking",
        body_preview: "Confirmed",
        body_text: "Confirmed for 4 PM",
      },
    });
    const reply = await svc.replyToMessage({
      message_id: 12,
      to_email: "patient@example.com",
      subject: "Re: Booking",
      body_text: "Confirmed for 4 PM",
    });
    expect(reply.id).toBe(88);
    expect(postMock).toHaveBeenCalledWith("http://api.test/api/crm/email/campaigns/inbox/reply", {
      message_id: 12,
      to_email: "patient@example.com",
      subject: "Re: Booking",
      body_text: "Confirmed for 4 PM",
    });
  });
});

describe("WhatsAppCrmService image upload & media download", () => {
  beforeEach(() => {
    getMock.mockReset();
    postMock.mockReset();
    axiosGetMock.mockReset();
  });

  it("uploads an image via multipart FormData and sends caption", async () => {
    postMock.mockResolvedValue({
      item: {
        id: 42,
        conversation_id: 9,
        direction: "outbound",
        message_type: "image",
        text_content: "Prescription copy",
        media_id: "wa-media-123",
        status: "sent",
      },
    });
    const { WhatsAppCrmService } = await import("@/services/whatsappCrm.service");
    const svc = new WhatsAppCrmService();
    const file = new File(["pngbytes"], "photo.png", { type: "image/png" });

    const saved = await svc.sendImage(9, file, "  Prescription copy  ");
    expect(saved.message_type).toBe("image");
    expect(saved.media_id).toBe("wa-media-123");

    expect(postMock).toHaveBeenCalledTimes(1);
    const [url, body] = postMock.mock.calls[0];
    expect(url).toBe("http://api.test/api/crm/whatsapp/conversations/9/messages/image");
    expect(body).toBeInstanceOf(FormData);
    expect((body as FormData).get("file")).toBe(file);
    expect((body as FormData).get("caption")).toBe("Prescription copy");
  });

  it("fetches authenticated media blob for a stored WhatsApp image", async () => {
    const fakeBlob = new Blob(["jpg"], { type: "image/jpeg" });
    axiosGetMock.mockResolvedValue({ data: fakeBlob });
    const { WhatsAppCrmService } = await import("@/services/whatsappCrm.service");
    const svc = new WhatsAppCrmService();

    const result = await svc.fetchMessageMediaBlob(77);
    expect(result).toBe(fakeBlob);
    expect(axiosGetMock).toHaveBeenCalledWith(
      "http://api.test/api/crm/whatsapp/messages/77/media",
      {
        headers: { Authorization: "Bearer jwt-token-test" },
        responseType: "blob",
        timeout: 30000,
      },
    );
  });

  it("renders caption or human media label and upserts image messages cleanly", () => {
    const msg: WhatsAppMessageDto = {
      id: 5,
      organisation_id: 1,
      whatsapp_connection_id: 2,
      conversation_id: 3,
      provider_message_id: "wamid.1",
      direction: "inbound",
      message_type: "image",
      text_content: "",
      media_id: "media-9",
      status: "received",
      failure_reason: "",
      provider_timestamp: "2026-11-28T10:00:00Z",
      created_at: "2026-11-28T10:00:00Z",
      updated_at: "2026-11-28T10:00:00Z",
    };
    expect(messageBody(msg)).toBe("Photo");
    expect(messageBody({ ...msg, text_content: "Front view" })).toBe("Front view");
    const list = upsertMessage([], msg);
    expect(upsertMessage(list, { ...msg, text_content: "Updated caption" })).toHaveLength(1);
  });
});
