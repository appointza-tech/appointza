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
});
