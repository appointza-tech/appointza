import { ActionRes } from "@/models/actionres.model";
import type {
  WhatsAppDripEnrollLeadsReq,
  WhatsAppDripEnrollResult,
  WhatsAppDripSequenceDto,
  WhatsAppDripSequenceUpsertReq,
} from "@/models/whatsappDripSequence.model";
import { AxiosHelperUtils } from "@/utils/axioshelper.utils";
import { environment } from "@/utils/environment";

export class WhatsAppDripSequenceService {
  http: AxiosHelperUtils;

  constructor() {
    this.http = new AxiosHelperUtils();
  }

  get baseurl(): string {
    return environment.baseurl + "/api/WhatsAppDripSequence";
  }

  async select(params?: {
    search?: string;
    status?: string;
    limit?: number;
  }): Promise<WhatsAppDripSequenceDto[]> {
    const qs = new URLSearchParams();
    if (params?.search) qs.set("search", params.search);
    if (params?.status) qs.set("status", params.status);
    if (params?.limit) qs.set("limit", String(params.limit));
    const query = qs.toString();
    const resp = await this.http.get<ActionRes<WhatsAppDripSequenceDto[]>>(
      `${this.baseurl}${query ? `?${query}` : ""}`,
    );
    return resp.item ?? [];
  }

  async create(body: WhatsAppDripSequenceUpsertReq): Promise<WhatsAppDripSequenceDto> {
    const resp = await this.http.post<ActionRes<WhatsAppDripSequenceDto>>(this.baseurl, body);
    if (!resp.item) throw new Error("Failed to create drip sequence.");
    return resp.item;
  }

  async update(id: number, body: WhatsAppDripSequenceUpsertReq): Promise<WhatsAppDripSequenceDto> {
    const resp = await this.http.put<ActionRes<WhatsAppDripSequenceDto>>(`${this.baseurl}/${id}`, body);
    if (!resp.item) throw new Error("Failed to update drip sequence.");
    return resp.item;
  }

  async enroll(id: number, body: WhatsAppDripEnrollLeadsReq): Promise<WhatsAppDripEnrollResult> {
    const resp = await this.http.post<ActionRes<WhatsAppDripEnrollResult>>(
      `${this.baseurl}/${id}/enroll`,
      body,
    );
    if (!resp.item) throw new Error("Enroll failed.");
    return resp.item;
  }

  async pause(id: number): Promise<WhatsAppDripSequenceDto> {
    const resp = await this.http.post<ActionRes<WhatsAppDripSequenceDto>>(`${this.baseurl}/${id}/pause`, {});
    if (!resp.item) throw new Error("Pause failed.");
    return resp.item;
  }

  async resume(id: number): Promise<WhatsAppDripSequenceDto> {
    const resp = await this.http.post<ActionRes<WhatsAppDripSequenceDto>>(`${this.baseurl}/${id}/resume`, {});
    if (!resp.item) throw new Error("Resume failed.");
    return resp.item;
  }
}