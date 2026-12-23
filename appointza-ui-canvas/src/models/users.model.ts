export class Users {
  id: number = 0;
  name: string = '';
  email: string = '';
  mobile: string = '';
  mobilecountrycode: string = '';
  designation: string = '';
  otp: string = '';
  otpexpirationtime: Date = new Date();
  organisationid: number = 0;
  locationid: number = 0;
  version: number = 0;
  createdby: number = 0;
  createdon: Date = new Date();
  modifiedby: number = 0;
  modifiedon: Date = new Date();
  attributes: Users.AttributesData = new Users.AttributesData();
  isactive: boolean = false;
  issuspended: boolean = false;
  parentid: number = 0;
  isfactory: boolean = false;
  notes: string = '';
  profileimage: number = 0;
}

export namespace Users {
  export class AttributesData {
    permission: UsersPermissionData = new UsersPermissionData();
   }
}

export class UsersSelectReq {
  id: number = 0;
  mobile: string = '';
  organisationid: number = 0;
}

export class StaffInviteLookupReq {
  mobile: string = '';
}

export class StaffInviteLookupRes {
  exists: boolean = false;
  can_invite: boolean = false;
  belongs_to_other_organisation: boolean = false;
  userid: number = 0;
  display_name: string = '';
  email: string = '';
  mobile: string = '';
  message: string = '';
}

export class UsersDeleteReq {
  id: number = 0;
  version: number = 0;
}

export class UsersRegisterReq {
  organisationimageid: number = 0;
  organisationname: string = '';
  organisationgstnumber: string = '';
  organisationlogo: number = 0;
  secondarytypecode: string = ""
  secondarytype: number = 0
  primarytype: number = 0
  primarytypecode: string = ""
  organisationtype: number = 0;
  latitude: number = 0;
  longitude: number = 0;
  googlelocation: string = '';
  locationname: string = '';
  locationaddressline1: string = '';
  locationaddressline2: string = '';
  locationcity: string = '';
  locationstate: string = '';
  locationcountry: string = '';
  locationpincode: string = '';
  username: string = '';
  useremail: string = '';
  usermobile: string = '';
  usermobilecountrycode: string = '';
  userdesignation: string = '';
  profileimage: number = 0;
  plan_code: string = '';
  referral_code: string = '';
  /** Business signup — backend creates a draft Organisation linked to this user. */
  is_business_registration: boolean = false;
}

export class UsersRegisterRes {
  mobile: string = '';
  name: string = '';
}

export class UsersLoginReq {
  mobile: string = '';
  otp: string = '';
}

export class UsersContext {
  userid: number = 0;
  usermobile: string = '';
  username: string = '';
  useremail: string = '';
  userimageid: number = 0;
  userpermission: UsersPermissionData = new UsersPermissionData();
  organisationid: number = 0;
  organisationname: string = '';
  organisationlocationid: number = 0;
  organisationlocationname: string = '';
  refreshtoken: string = '';
  accesstoken: string = '';
  static value: any;
}

export class UsersPermissionData {
  // New editandview privileges (single boolean for each)
  editandviewDashboard: boolean = false;
  editandviewAppointments: boolean = false;
  editandviewEvents: boolean = false;
  editandviewCreateService: boolean = false;
  editandviewCreateEvent: boolean = false;
  editandviewClients: boolean = false;
  editandviewBusinessHours: boolean = false;
  editandviewStaffManagement: boolean = false;
  editandviewLocationManagement: boolean = false;
  editandviewTemplates: boolean = false;
  editandviewPaymentSettings: boolean = false;
  editandviewBusinessvalues: boolean = false;
  editandviewSocial: boolean = false;
}

export class UsersPermissionGroupData {
  view: boolean = false;
  manage: boolean = false;
}

export class UsersGetOtpReq {
  mobile: string = '';
}

export class UsersGetOtpRes {
  mobile: string = '';
  name: string = '';
}

export class UsersMergeDesign {
  designid: number = 0;
  categoryid: number = 0;
  subcategoryid: number = 0;
  productid: number = 0;
  issizeset: boolean = false;
  iscolourset: boolean = false;
  designcode: string = '';
  price: number = 0;
  imagelist: number[] = [];
  attributelist: UsersCreateDesignReqAttributeData[] = [];
  colourlist: UsersCreateDesignReqAttributeData[] = [];
  sizelist: UsersCreateDesignReqAttributeData[] = [];
  skulist: UserSkuData[] = [];
}

export class UserSkuData {
  colourid: number = 0;
  colourname: string = '';
  colourimage: number = 0;
  sizeid: number = 0;
  sizename: string = '';
  price: number = 0;
}

export class UsersCreateDesignReqAttributeData {
  attributeid: number = 0;
  attributename: string = '';
  attributevalueid: number = 0;
  attributevaluename: string = '';
  attributevalueimage: number = 0;
}

export class UsersSupplierInviteScreenReq {
  searchstring: string = '';
}

export class UsersSupplierInviteScreenRes {
  organisationid: number = 0;
  organisationname: string = '';
  isconnected: boolean = false;
}

export class UsersConnectionRequestReq {
  organisationid: number = 0;
}

export class UsersAcceptConnectionRequestReq {
  notificationid: number = 0;
}

export class UsersAddColourSetToCartReq {
  designid: number = 0;
  quantity: number = 0;
}

export class UserUpdateOrderStatusReq {
  orderid: number = 0;
}

export enum REFERENCETYPE {
  ORGANISATIONPRIMARYTYPE  = 1,
  ORGANISATIONSECONDARYTYPE  = 2,
  APPOINTMENTSTATUS  = 3,
  APPOINTMENTTASK=4,
  CANCELLATION_REASON
}

export class Organisationdeletereq
{
    organisationid : number =0

    userid : number =0

    otp:string = ""
}