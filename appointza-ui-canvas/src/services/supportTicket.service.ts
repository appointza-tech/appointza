import type { SupportTicket, SupportTicketCreateReq } from "@/models/supportTicket.model";
import { AxiosHelperUtils } from "@/utils/axioshelper.utils";
import { environment } from "@/utils/environment";

type Env<T> = { item?: T; message?: string };

export class SupportTicketService {
  private http = new AxiosHelperUtils();

  get baseurl(): string {
    return `${environment.baseurl}/api/SupportTicket`;
  }

  async create(req: SupportTicketCreateReq): Promise<SupportTicket> {
    const res = await this.http.post<Env<SupportTicket>>(`${this.baseurl}/Create`, { item: req });
    if (!res?.item) throw new Error(res?.message || "Could not create support ticket.");
    return res.item;
  }
}

export const supportTicketService = new SupportTicketService();
