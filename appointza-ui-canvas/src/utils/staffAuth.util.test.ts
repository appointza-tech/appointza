import { LocationService } from "@/services/location.service";
import { describe, expect, it } from "vitest";
import {
  isOrganizationUserContext,
  isStaffUserContext,
  resolveOrganizationAuthPath,
} from "@/utils/businessOnboarding.util";

describe("Staff login identity", () => {
  it("treats staff with location and no organisationid as organisation users", () => {
    const staff = { organisationid: 0, organisationlocationid: 29, isStaff: true };
    expect(isStaffUserContext(staff)).toBe(true);
    expect(isOrganizationUserContext(staff)).toBe(true);
    expect(resolveOrganizationAuthPath(staff)).toBe("/organization/dashboard");
  });

  it("keeps owners and customers on their existing paths", () => {
    expect(isOrganizationUserContext({ organisationid: 26 })).toBe(true);
    expect(isStaffUserContext({ organisationid: 26, organisationlocationid: 29 })).toBe(false);
    expect(isOrganizationUserContext({ organisationid: 0, organisationlocationid: 0 })).toBe(false);
    expect(resolveOrganizationAuthPath({ organisationid: 0 })).toBe("/explore");
  });
  it("recognises staff without an isStaff flag", () => {
    for (const staff of [
      { organisationid: 0, organisationlocationid: 29 },
      { organisationid: 0, organisationlocationid: 29, isStaff: false },
      { organisationid: 0, locationid: 29 },
    ]) {
      expect(isStaffUserContext(staff)).toBe(true);
      expect(isOrganizationUserContext(staff)).toBe(true);
      expect(resolveOrganizationAuthPath(staff)).toBe("/organization/dashboard");
      expect(LocationService.isStaff(staff)).toBe(true);
    }
  });

  it("never treats an owner as staff and leaves customers as customers", () => {
    const owner = { organisationid: 26, organisationlocationid: 29, locationid: 29, isStaff: true };
    expect(isStaffUserContext(owner)).toBe(false);
    expect(LocationService.isStaff(owner)).toBe(false);
    expect(isOrganizationUserContext(owner)).toBe(true);

    const customer = { organisationid: 0, organisationlocationid: 0, isStaff: false };
    expect(isStaffUserContext(customer)).toBe(false);
    expect(LocationService.isStaff(customer)).toBe(false);
    expect(isOrganizationUserContext(customer)).toBe(false);
    expect(LocationService.isStaff(null)).toBe(false);
  });
});
