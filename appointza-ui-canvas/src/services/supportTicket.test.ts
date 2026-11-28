import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";
import axios from "axios";
import { supportTicketService } from "@/services/supportTicket.service";
import { superAdminService } from "@/services/superAdmin.service";

describe("Support ticket workflow", () => {
  beforeEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
  });

  it("posts ticket payload to /api/SupportTicket/Create", async () => {
    const postSpy = vi.spyOn(
      (supportTicketService as unknown as { http: { post: (...args: unknown[]) => Promise<unknown> } }).http,
      "post",
    ).mockResolvedValue({
      item: {
        id: 101,
        organisation_id: 26,
        user_id: 5,
        module: "Bookings / Appointments",
        what_tried: "Reschedule an appointment",
        details: "Save failed",
        screen_id: "appointments",
        current_url: "/organization/appointments",
        status: "open",
        created_at: "2026-11-28T09:00:00Z",
        updated_at: "2026-11-28T09:00:00Z",
      },
    });

    const ticket = await supportTicketService.create({
      module: "Bookings / Appointments",
      what_tried: "Reschedule an appointment",
      details: "Save failed",
      screen_id: "appointments",
      current_url: "/organization/appointments",
    });

    expect(ticket.id).toBe(101);
    expect(ticket.status).toBe("open");
    expect(postSpy).toHaveBeenCalledWith(
      expect.stringContaining("/api/SupportTicket/Create"),
      {
        item: {
          module: "Bookings / Appointments",
          what_tried: "Reschedule an appointment",
          details: "Save failed",
          screen_id: "appointments",
          current_url: "/organization/appointments",
        },
      },
    );
  });

  it("lists and resolves support tickets via SuperAdminService", async () => {
    localStorage.setItem("auth_token", "sa-jwt");
    const axiosPost = vi.spyOn(axios, "post");

    axiosPost.mockResolvedValueOnce({
      data: {
        item: {
          items: [{ id: 101, status: "open", module: "Staff", what_tried: "Invite staff" }],
          total: 1,
          page: 1,
          page_size: 20,
        },
      },
    });

    const list = await superAdminService.listSupportTickets({
      page: 1,
      pageSize: 20,
      search: "invite",
      status: "open",
    });

    expect(list.total).toBe(1);
    expect(list.items[0].id).toBe(101);
    expect(axiosPost).toHaveBeenNthCalledWith(
      1,
      expect.stringContaining("/api/SuperAdmin/ListSupportTickets"),
      { item: { status: "open", search: "invite", page: 1, page_size: 20 } },
      expect.objectContaining({
        headers: expect.objectContaining({ Authorization: "Bearer sa-jwt" }),
      }),
    );

    axiosPost.mockResolvedValueOnce({
      data: {
        item: {
          id: 101,
          status: "resolved",
          resolver_notes: "Permissions synced",
        },
      },
    });

    const resolved = await superAdminService.resolveSupportTicket(101, " Permissions synced ");
    expect(resolved.status).toBe("resolved");
    expect(axiosPost).toHaveBeenNthCalledWith(
      2,
      expect.stringContaining("/api/SuperAdmin/ResolveSupportTicket"),
      { item: { id: 101, resolver_notes: "Permissions synced" } },
      expect.anything(),
    );
  });

  it("wires /super-admin/tickets route, sidebar link, and mobile display", () => {
    const appSource = readFileSync(resolve(process.cwd(), "src/App.tsx"), "utf8");
    const layoutSource = readFileSync(
      resolve(process.cwd(), "src/components/superadmin/SuperAdminLayout.tsx"),
      "utf8",
    );
    const pageSource = readFileSync(
      resolve(process.cwd(), "src/pages/superadmin/SupportTickets.tsx"),
      "utf8",
    );

    expect(appSource).toContain('<Route path="tickets" element={<SuperAdminSupportTickets />} />');
    expect(layoutSource).toContain('to: "/super-admin/tickets"');
    expect(pageSource).toContain("ticket.user_mobile");
  });
});
