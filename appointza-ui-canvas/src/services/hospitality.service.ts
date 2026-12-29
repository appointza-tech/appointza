import { ActionReq } from "../models/actionreq.model";
import { ActionRes } from "../models/actionres.model";
import {
  HospitalityContentSaveReq,
  HospitalityProfileSelectReq,
  HospitalityProfileSettingsReq,
  OrganisationHospitalityProfile,
  OrganisationRoom,
  OrganisationRoomDeleteReq,
  OrganisationRoomIdReq,
  OrganisationRoomSelectReq,
  OrganisationRoomStatusBoardRes,
  OrganisationRoomStatusReq,
  OrganisationRoomStatusUpdateReq,
  OrganisationRoomStatusEvent,
  OrganisationRoomStatusEventSelectReq,
  OrganisationRoomStayActionReq,
  OrganisationRoomAdminCreateStayReq,
  RoomStayRecord,
} from "../models/hospitality.model";
import { AxiosHelperUtils } from "../utils/axioshelper.utils";
import { getApiErrorMessage } from "../utils/apiError.util";
import { environment } from "../utils/environment";
import { maybeTrackBusinessActivatedFromCreate } from "@/lib/analytics";

export class HospitalityService {
  http: AxiosHelperUtils;

  constructor() {
    this.http = new AxiosHelperUtils();
  }

  get contentBase(): string {
    return `${environment.baseurl}/api/OrganisationHospitalityContent`;
  }

  get roomBase(): string {
    return `${environment.baseurl}/api/OrganisationRoom`;
  }

  async getProfile(organisationId: number) {
    const postdata = new ActionReq<HospitalityProfileSelectReq>();
    postdata.item = { organisation_id: organisationId };
    const resp = await this.http.post<ActionRes<OrganisationHospitalityProfile>>(
      `${this.contentBase}/GetProfile`,
      postdata,
    );
    return resp.item ?? new OrganisationHospitalityProfile();
  }

  async saveSettings(req: HospitalityProfileSettingsReq) {
    const postdata = new ActionReq<HospitalityProfileSettingsReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<OrganisationHospitalityProfile>>(
      `${this.contentBase}/SaveSettings`,
      postdata,
    );
    return resp.item ?? new OrganisationHospitalityProfile();
  }

  async saveContent(req: HospitalityContentSaveReq) {
    const postdata = new ActionReq<HospitalityContentSaveReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<OrganisationHospitalityProfile>>(
      `${this.contentBase}/SaveContent`,
      postdata,
    );
    return resp.item ?? new OrganisationHospitalityProfile();
  }

  async selectRooms(req: OrganisationRoomSelectReq) {
    const postdata = new ActionReq<OrganisationRoomSelectReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<OrganisationRoom[]>>(
      `${this.roomBase}/Select`,
      postdata,
    );
    return resp.item ?? [];
  }

  async saveRoom(room: OrganisationRoom) {
    const postdata = new ActionReq<OrganisationRoom>();
    postdata.item = room;
    try {
      const resp = await this.http.post<ActionRes<OrganisationRoom>>(
        `${this.roomBase}/Save`,
        postdata,
        false,
        {},
        { timeout: 25000 },
      );
      if (resp?.error) throw new Error(resp.error);
      if (!resp?.item) throw new Error("Room save did not return a saved record.");
      if (!(Number(room.id) > 0)) {
        maybeTrackBusinessActivatedFromCreate(resp.item, "room");
      }
      return resp.item;
    } catch (err) {
      throw new Error(getApiErrorMessage(err, "Could not save room."));
    }
  }

  async deleteRoom(req: OrganisationRoomDeleteReq) {
    const postdata = new ActionReq<OrganisationRoomDeleteReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<boolean>>(
      `${this.roomBase}/Delete`,
      postdata,
    );
    return resp.item ?? false;
  }

  async getStatusBoard(req: OrganisationRoomStatusReq) {
    const postdata = new ActionReq<OrganisationRoomStatusReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<OrganisationRoomStatusBoardRes>>(
      `${this.roomBase}/GetStatusBoard`,
      postdata,
    );
    return resp.item ?? null;
  }

  async updateRoomStatus(req: OrganisationRoomStatusUpdateReq) {
    const postdata = new ActionReq<OrganisationRoomStatusUpdateReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<boolean>>(
      `${this.roomBase}/UpdateStatus`,
      postdata,
    );
    return resp.item ?? false;
  }

  async checkoutRoom(req: OrganisationRoomIdReq) {
    const postdata = new ActionReq<OrganisationRoomIdReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<boolean>>(
      `${this.roomBase}/Checkout`,
      postdata,
    );
    return resp.item ?? false;
  }

  async markRoomClean(req: OrganisationRoomIdReq) {
    const postdata = new ActionReq<OrganisationRoomIdReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<boolean>>(
      `${this.roomBase}/MarkClean`,
      postdata,
    );
    return resp.item ?? false;
  }

  async updateStayAction(req: OrganisationRoomStayActionReq) {
    const postdata = new ActionReq<OrganisationRoomStayActionReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<boolean>>(
      `${this.roomBase}/UpdateStayAction`,
      postdata,
    );
    return resp.item ?? false;
  }

  async selectRoomStatusEvents(req: OrganisationRoomStatusEventSelectReq) {
    const postdata = new ActionReq<OrganisationRoomStatusEventSelectReq>();
    postdata.item = req;
    const resp = await this.http.post<ActionRes<OrganisationRoomStatusEvent[]>>(
      `${this.roomBase}/SelectStatusEvents`,
      postdata,
    );
    return resp.item ?? [];
  }

  async adminCreateStay(req: OrganisationRoomAdminCreateStayReq) {
    const postdata = new ActionReq<OrganisationRoomAdminCreateStayReq>();
    postdata.item = req;
    try {
      const resp = await this.http.post<ActionRes<RoomStayRecord>>(
        `${this.roomBase}/AdminCreateStay`,
        postdata,
      );
      if (resp?.error) throw new Error(resp.error);
      if (!resp?.item) throw new Error("Could not create room stay.");
      return resp.item;
    } catch (err) {
      throw new Error(getApiErrorMessage(err, "Could not create room stay."));
    }
  }
}

export const hospitalityService = new HospitalityService();
