import { beforeEach, describe, expect, it } from "vitest";
import { UserTypeUtil } from "@/utils/userType.util";
import { PrivilegeUtil } from "@/utils/privilege.util";
import {
  ORGANIZATION_POST_LOGIN_PATH,
  resolvePostLoginPath,
  SUPER_ADMIN_POST_LOGIN_PATH,
  USER_POST_LOGIN_PATH,
} from "@/utils/postAuthNavigation";
import {
  applyAssumedOrganisationSession,
  getAssumedOrganisation,
  isAssumingOrganisation,
  restoreSuperAdminSession,
  stashSuperAdminSession,
} from "@/utils/superAdminAssumeOrg.util";
import { UsersContext, UsersPermissionData } from "@/models/users.model";

describe("User utilities", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  describe("UserTypeUtil", () => {
    it("distinguishes normal user, staff member, and organisation user", () => {
      const normalUser = Object.assign(new UsersContext(), {
        userid: 1,
        organisationid: 0,
        organisationlocationid: 0,
      });
      const staffUser = Object.assign(new UsersContext(), {
        userid: 2,
        isStaff: true,
        organisationid: 0,
        organisationlocationid: 29,
        organisationlocationname: "Adyar",
      });
      const orgUser = Object.assign(new UsersContext(), {
        userid: 3,
        organisationid: 26,
        organisationname: "Aura Salon",
        organisationlocationid: 29,
        organisationlocationname: "Adyar",
      });

      expect(UserTypeUtil.isNormalUser(normalUser)).toBe(true);
      expect(UserTypeUtil.getUserType(normalUser)).toBe("Normal User");
      expect(UserTypeUtil.shouldShowStaffFeatures(normalUser)).toBe(false);

      expect(UserTypeUtil.isStaff(staffUser)).toBe(true);
      expect(UserTypeUtil.getUserType(staffUser)).toBe("Staff Member");
      expect(UserTypeUtil.shouldShowOrganizationFeatures(staffUser)).toBe(false);
      expect(UserTypeUtil.shouldShowStaffFeatures(staffUser)).toBe(true);
      expect(UserTypeUtil.getDetailedUserType(staffUser)).toBe("Staff Member (Location: Adyar)");

      expect(UserTypeUtil.isOrganizationUser(orgUser)).toBe(true);
      expect(UserTypeUtil.getUserType(orgUser)).toBe("Organization User");
      expect(UserTypeUtil.hasOrganizationAccess(orgUser)).toBe(true);
      expect(UserTypeUtil.hasLocationAccess(orgUser)).toBe(true);
      expect(UserTypeUtil.getDetailedUserType(orgUser)).toBe("Organization User (Aura Salon - Location: Adyar)");
      expect(UserTypeUtil.getUserType(null)).toBe("Unknown");
    });

    it("recognises staff without the isStaff flag and always gives owners full access", () => {
      const staffWithoutFlag = Object.assign(new UsersContext(), { organisationid: 0, organisationlocationid: 29 });
      expect(UserTypeUtil.isStaff(staffWithoutFlag)).toBe(true);
      expect(UserTypeUtil.getUserType(staffWithoutFlag)).toBe("Staff Member");
      expect(UserTypeUtil.isStaff({ organisationid: 0, organisationlocationid: 29, isStaff: false })).toBe(true);
      expect(UserTypeUtil.isStaff({ organisationid: 0, locationid: 29 })).toBe(true);
      expect(UserTypeUtil.isStaff({ organisationid: 0, isStaff: true })).toBe(true);

      const owner = Object.assign(new UsersContext(), { organisationid: 26, organisationlocationid: 29 });
      expect(UserTypeUtil.isStaff({ organisationid: 26, organisationlocationid: 29, isStaff: true })).toBe(false);
      expect(UserTypeUtil.isStaff({ organisationid: 26, locationid: 29, isStaff: true })).toBe(false);
      expect(UserTypeUtil.isStaff(owner)).toBe(false);
      expect(UserTypeUtil.getUserType(owner)).toBe("Organization User");

      expect(UserTypeUtil.isStaff({ organisationid: 0, organisationlocationid: 0 })).toBe(false);
      expect(UserTypeUtil.isStaff(null)).toBe(false);
      expect(UserTypeUtil.isStaff(undefined)).toBe(false);
    });
  });

  describe("PrivilegeUtil", () => {
    it("checks editandview flags and maps organisation routes", () => {
      const perms = Object.assign(new UsersPermissionData(), {
        editandviewDashboard: true,
        editandviewAppointments: true,
        editandviewCreateService: false,
        editandviewBusinessHours: false,
        editandviewStaffManagement: true,
        editandviewLocationManagement: true,
      });

      expect(PrivilegeUtil.hasDashboardAccess(perms)).toBe(true);
      expect(PrivilegeUtil.canAccessRoute(perms, "/organization/dashboard", false)).toBe(true);
      expect(PrivilegeUtil.canAccessRoute(perms, "/organization/dashboard", true)).toBe(true);

      expect(PrivilegeUtil.hasAppointmentAccess(perms, true)).toBe(true);
      expect(PrivilegeUtil.hasServiceAccess(perms)).toBe(false);
      expect(PrivilegeUtil.canAccessRoute(perms, "/organization/timing")).toBe(false);

      expect(PrivilegeUtil.hasStaffManagementAccess(perms, true)).toBe(true);
      expect(PrivilegeUtil.hasLocationAccess(perms, false)).toBe(true);
      expect(PrivilegeUtil.hasLocationAccess(perms, true)).toBe(true);

      expect(PrivilegeUtil.canAccessRoute(perms, "/organization/unmapped-screen")).toBe(true);
      expect(PrivilegeUtil.canAccessRoute(null, "/organization/dashboard")).toBe(false);
    });
  });

  describe("postAuthNavigation", () => {
    it("resolves customer, organisation, and super-admin post-login destinations", () => {
      expect(resolvePostLoginPath("user")).toBe(USER_POST_LOGIN_PATH);
      expect(resolvePostLoginPath("user", "/user/dashboard")).toBe(USER_POST_LOGIN_PATH);
      expect(resolvePostLoginPath("user", "/login")).toBe(USER_POST_LOGIN_PATH);
      expect(resolvePostLoginPath("user", "/book-appointment/26/29")).toBe("/book-appointment/26/29");

      expect(resolvePostLoginPath("organization")).toBe(ORGANIZATION_POST_LOGIN_PATH);
      expect(resolvePostLoginPath("organization", "/organization/appointments")).toBe("/organization/appointments");

      expect(resolvePostLoginPath("user", "/explore", { isSuperAdmin: true })).toBe(SUPER_ADMIN_POST_LOGIN_PATH);
      expect(resolvePostLoginPath("user", "/super-admin/organisations", { isSuperAdmin: true })).toBe(
        "/super-admin/organisations",
      );
      expect(resolvePostLoginPath("user", "https://salon.appointza.com/book")).toBe("https://salon.appointza.com/book");
    });
  });

  describe("superAdminAssumeOrg.util", () => {
    it("snapshots super-admin session, switches into assumed org, and restores cleanly", () => {
      localStorage.setItem("auth_token", "sa-token");
      localStorage.setItem("refresh_token", "sa-refresh");
      localStorage.setItem("user_context", JSON.stringify({ userid: 1, issuperadmin: true }));
      localStorage.setItem("user_type", "user");

      stashSuperAdminSession({
        organisationid: 26,
        organisationname: "Aura Salon",
        returnPath: "/super-admin/organisations/26",
      });
      expect(isAssumingOrganisation()).toBe(true);
      expect(getAssumedOrganisation()?.organisationname).toBe("Aura Salon");

      applyAssumedOrganisationSession({
        accesstoken: "org-token",
        refreshtoken: "org-refresh",
        organisationid: 26,
        organisationlocationid: 29,
      });
      expect(localStorage.getItem("auth_token")).toBe("org-token");
      expect(localStorage.getItem("user_type")).toBe("organization");
      expect(localStorage.getItem("organizationlocationid")).toBe("29");

      const returnPath = restoreSuperAdminSession();
      expect(returnPath).toBe("/super-admin/organisations/26");
      expect(isAssumingOrganisation()).toBe(false);
      expect(localStorage.getItem("auth_token")).toBe("sa-token");
      expect(localStorage.getItem("user_type")).toBe("user");
    });
  });
});
