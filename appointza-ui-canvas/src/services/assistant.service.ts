import {
  AssistantChatRequest,
  AssistantChatResponse,
  AssistantConfirmRequest,
  AssistantStatusResponse,
} from "../models/assistant.model";
import { AxiosHelperUtils } from "../utils/axioshelper.utils";
import { environment } from "../utils/environment";

export class AssistantService {
  private http = new AxiosHelperUtils();

  get baseurl(): string {
    return environment.baseurl + "/api/assistant";
  }

  async status(): Promise<AssistantStatusResponse> {
    return this.http.get<AssistantStatusResponse>(`${this.baseurl}/status`);
  }

  async chat(request: AssistantChatRequest): Promise<AssistantChatResponse> {
    return this.http.post<AssistantChatResponse>(`${this.baseurl}/chat`, request);
  }

  async confirm(request: AssistantConfirmRequest): Promise<AssistantChatResponse> {
    return this.http.post<AssistantChatResponse>(`${this.baseurl}/actions/confirm`, request);
  }
}

export const assistantService = new AssistantService();
