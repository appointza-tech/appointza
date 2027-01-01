import { ActionRes } from "@/models/actionres.model";
import type {
  SocialAccountDto,
  SocialBookingLinksDto,
  SocialCaptionLimitDto,
  SocialMediaAssetDto,
  SocialOAuthStartRes,
  SocialPostDto,
  SocialPostUpsertReq,
  SocialPublishAttemptDto,
} from "@/models/social.model";
import { AxiosHelperUtils } from "@/utils/axioshelper.utils";
import { environment } from "@/utils/environment";

export class SocialService {
  http: AxiosHelperUtils;

  constructor() {
    this.http = new AxiosHelperUtils();
  }

  get baseurl(): string {
    return environment.baseurl + "/api/social";
  }

  async limits(): Promise<SocialCaptionLimitDto[]> {
    const resp = await this.http.get<ActionRes<SocialCaptionLimitDto[]>>(`${this.baseurl}/limits`);
    return resp.item ?? [];
  }

  async listAccounts(): Promise<SocialAccountDto[]> {
    const resp = await this.http.get<ActionRes<SocialAccountDto[]>>(`${this.baseurl}/accounts`);
    return resp.item ?? [];
  }

  async startOAuth(network: string): Promise<SocialOAuthStartRes> {
    const resp = await this.http.post<ActionRes<SocialOAuthStartRes>>(`${this.baseurl}/accounts/oauth/start`, { network });
    if (!resp.item) throw new Error("Could not start OAuth.");
    return resp.item;
  }

  async sandboxConnect(network: string): Promise<SocialAccountDto> {
    const resp = await this.http.post<ActionRes<SocialAccountDto>>(`${this.baseurl}/accounts/sandbox-connect`, { network });
    if (!resp.item) throw new Error("Sandbox connect failed.");
    return resp.item;
  }

  async connectBluesky(identifier: string, app_password: string): Promise<SocialAccountDto> {
    const resp = await this.http.post<ActionRes<SocialAccountDto>>(`${this.baseurl}/accounts/bluesky/connect`, {
      identifier,
      app_password,
    });
    if (!resp.item) throw new Error("Bluesky connect failed.");
    return resp.item;
  }

  async disconnect(id: string): Promise<void> {
    await this.http.post(`${this.baseurl}/accounts/${id}/disconnect`, {});
  }

  async toggle(id: string, enabled: boolean): Promise<SocialAccountDto> {
    const resp = await this.http.post<ActionRes<SocialAccountDto>>(`${this.baseurl}/accounts/${id}/toggle`, { enabled });
    if (!resp.item) throw new Error("Could not update account.");
    return resp.item;
  }

  async health(id: string): Promise<SocialAccountDto> {
    const resp = await this.http.post<ActionRes<SocialAccountDto>>(`${this.baseurl}/accounts/${id}/health`, {});
    if (!resp.item) throw new Error("Health check failed.");
    return resp.item;
  }

  async bookingLinks(): Promise<SocialBookingLinksDto> {
    const resp = await this.http.get<ActionRes<SocialBookingLinksDto>>(`${this.baseurl}/booking-links`);
    return resp.item ?? { booking_url: "", slug: "", promo_links: [] };
  }

  async listPosts(status?: string): Promise<SocialPostDto[]> {
    const qs = status ? `?status=${encodeURIComponent(status)}` : "";
    const resp = await this.http.get<ActionRes<SocialPostDto[]>>(`${this.baseurl}/posts${qs}`);
    return resp.item ?? [];
  }

  async calendar(params: { from_utc: string; to_utc: string; status?: string; network?: string }): Promise<SocialPostDto[]> {
    const qs = new URLSearchParams();
    qs.set("from_utc", params.from_utc);
    qs.set("to_utc", params.to_utc);
    if (params.status) qs.set("status", params.status);
    if (params.network) qs.set("network", params.network);
    const resp = await this.http.get<ActionRes<SocialPostDto[]>>(`${this.baseurl}/calendar?${qs.toString()}`);
    return resp.item ?? [];
  }

  async createPost(body: SocialPostUpsertReq): Promise<SocialPostDto> {
    const resp = await this.http.post<ActionRes<SocialPostDto>>(`${this.baseurl}/posts`, body);
    if (!resp.item) throw new Error("Could not save post.");
    return resp.item;
  }

  async updatePost(id: string, body: SocialPostUpsertReq): Promise<SocialPostDto> {
    const resp = await this.http.put<ActionRes<SocialPostDto>>(`${this.baseurl}/posts/${id}`, body);
    if (!resp.item) throw new Error("Could not update post.");
    return resp.item;
  }

  async deletePost(id: string): Promise<void> {
    await this.http.delete(`${this.baseurl}/posts/${id}`);
  }

  async reschedule(id: string, scheduled_at: string, scheduled_tz = "Asia/Kolkata"): Promise<SocialPostDto> {
    const resp = await this.http.post<ActionRes<SocialPostDto>>(`${this.baseurl}/posts/${id}/reschedule`, {
      scheduled_at,
      scheduled_tz,
    });
    if (!resp.item) throw new Error("Could not reschedule.");
    return resp.item;
  }

  async retryFailed(id: string): Promise<SocialPostDto> {
    const resp = await this.http.post<ActionRes<SocialPostDto>>(`${this.baseurl}/posts/${id}/retry`, {});
    if (!resp.item) throw new Error("Retry failed.");
    return resp.item;
  }

  async attempts(id: string): Promise<SocialPublishAttemptDto[]> {
    const resp = await this.http.get<ActionRes<SocialPublishAttemptDto[]>>(`${this.baseurl}/posts/${id}/attempts`);
    return resp.item ?? [];
  }

  async uploadMedia(file: File, altText = ""): Promise<SocialMediaAssetDto> {
    const data = new FormData();
    data.append("file", file);
    data.append("alt_text", altText);
    const resp = await this.http.post<ActionRes<SocialMediaAssetDto>>(`${this.baseurl}/media`, data);
    if (!resp.item) throw new Error("Media upload failed.");
    return resp.item;
  }
}
