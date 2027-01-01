import { ActionReq } from "../models/actionreq.model";
import { ActionRes } from "../models/actionres.model";
import {
  NearbyPlace,
  NearbyPlaceSaveReq,
  PublicNearbyPlace,
  parseNearbyPlace,
  parseNearbyPlaceList,
  parsePublicNearbyPlace,
} from "../models/nearbyPlace.model";
import { AxiosHelperUtils } from "../utils/axioshelper.utils";
import { environment } from "../utils/environment";

class NearbyPlaceService {
  private http = new AxiosHelperUtils();

  private get base(): string {
    return `${environment.baseurl}/api/OrganisationNearbyPlace`;
  }

  private list(resp: ActionRes<unknown> | undefined): NearbyPlace[] {
    if (resp?.error) throw new Error(resp.error);
    return parseNearbyPlaceList(resp?.item, parseNearbyPlace);
  }

  async select(organisationlocationid: number): Promise<NearbyPlace[]> {
    const req = new ActionReq<{ organisationlocationid: number }>();
    req.item = { organisationlocationid };
    return this.list(await this.http.post<ActionRes<unknown>>(`${this.base}/Select`, req));
  }

  async save(item: NearbyPlaceSaveReq): Promise<NearbyPlace[]> {
    const req = new ActionReq<NearbyPlaceSaveReq>();
    req.item = item;
    return this.list(await this.http.post<ActionRes<unknown>>(`${this.base}/Save`, req));
  }

  async remove(id: number): Promise<NearbyPlace[]> {
    const req = new ActionReq<{ id: number }>();
    req.item = { id };
    return this.list(await this.http.post<ActionRes<unknown>>(`${this.base}/Delete`, req));
  }

  async setVisibility(id: number, is_visible: boolean): Promise<NearbyPlace[]> {
    const req = new ActionReq<{ id: number; is_visible: boolean }>();
    req.item = { id, is_visible };
    return this.list(await this.http.post<ActionRes<unknown>>(`${this.base}/SetVisibility`, req));
  }

  async reorder(organisationlocationid: number, ids: number[]): Promise<NearbyPlace[]> {
    const req = new ActionReq<{ organisationlocationid: number; ids: number[] }>();
    req.item = { organisationlocationid, ids };
    return this.list(await this.http.post<ActionRes<unknown>>(`${this.base}/Reorder`, req));
  }

  /** Public, anonymous. Visible places only. */
  async selectPublic(locationId: number, organisationId = 0): Promise<PublicNearbyPlace[]> {
    const params = new URLSearchParams({ locationId: String(locationId) });
    if (organisationId > 0) params.set("organisationId", String(organisationId));
    const resp = await this.http.get<ActionRes<unknown>>(`${this.base}/Public?${params.toString()}`, true);
    return parseNearbyPlaceList(resp?.item, parsePublicNearbyPlace);
  }
}

export const nearbyPlaceService = new NearbyPlaceService();
