import { describe, expect, it } from "vitest";
import {
  canStaffManageSocialAccounts,
  captionIssue,
  countGraphemes,
  customerBlockedFromSocial,
  insertBookingLink,
} from "@/utils/socialCaption.util";
import { PrivilegeUtil } from "@/utils/privilege.util";
import { UsersPermissionData } from "@/models/users.model";

describe("Salespilot caption helpers", () => {
  it("counts graphemes for emoji sequences", () => {
    expect(countGraphemes("👨‍👩‍👧‍👦")).toBe(1);
    expect(countGraphemes("salon")).toBe(5);
  });

  it("inserts the Appointza booking link once", () => {
    const url = "https://aura.appointza.com";
    expect(insertBookingLink("Book today", url)).toBe(`Book today\n${url}`);
    expect(insertBookingLink(`Book today\n${url}`, url)).toBe(`Book today\n${url}`);
  });

  it("warns when a network caption is over the limit or missing media", () => {
    expect(captionIssue("bluesky", "a".repeat(301), 0)).toContain("300");
    expect(captionIssue("instagram", "Hello", 0)).toMatch(/media/i);
    expect(captionIssue("linkedin", "Hello", 0)).toBeNull();
  });
});

describe("Salespilot role gates", () => {
  it("lets owners manage accounts and blocks staff OAuth", () => {
    expect(canStaffManageSocialAccounts(false)).toBe(true);
    expect(canStaffManageSocialAccounts(true)).toBe(false);
  });

  it("blocks customers from organisation social screens", () => {
    expect(customerBlockedFromSocial("user", 0)).toBe(true);
    expect(customerBlockedFromSocial("organization", 26)).toBe(false);
  });

  it("maps /organization/social to editandviewSocial", () => {
    const perms = Object.assign(new UsersPermissionData(), { editandviewSocial: true });
    expect(PrivilegeUtil.canAccessRoute(perms, "/organization/social/calendar")).toBe(true);
    expect(PrivilegeUtil.getRequiredPermission("/organization/social/compose")).toBe("editandviewSocial");
    const denied = Object.assign(new UsersPermissionData(), { editandviewSocial: false });
    expect(PrivilegeUtil.canAccessRoute(denied, "/organization/social/accounts")).toBe(false);
  });
});
