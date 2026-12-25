import { expect, test, type Page } from "@playwright/test";

const mojibakeRupee = "\u00e2\u201a\u00b9";
const mojibakeMiddleDot = "\u00c2\u00b7";

function futureIso(daysAhead: number): string {
  const d = new Date();
  d.setDate(d.getDate() + daysAhead);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function todayIso(): string {
  return futureIso(0);
}

async function seedAdminSession(page: Page) {
  await page.addInitScript(() => {
    localStorage.setItem("auth_token", "e2e-admin-token");
    localStorage.setItem("user_type", "organization");
    localStorage.setItem(
      "user_context",
      JSON.stringify({
        userid: 101,
        usermobile: "9000000099",
        username: "QA Owner",
        useremail: "qa-owner@appointza.test",
        organisationid: 35,
        organisationlocationid: 37,
        accesstoken: "e2e-admin-token",
      }),
    );
    localStorage.setItem("selected_organisation_location_id", "37");
  });
}

async function seedCustomerSession(page: Page) {
  await page.addInitScript(() => {
    localStorage.setItem("auth_token", "e2e-user-token");
    localStorage.setItem("user_type", "user");
    localStorage.setItem(
      "user_context",
      JSON.stringify({
        userid: 94,
        usermobile: "8270612215",
        username: "Appointza Guest",
        useremail: "appointza@gmail.com",
        organisationid: 0,
        organisationlocationid: 0,
        accesstoken: "e2e-user-token",
      }),
    );
  });
}

async function mockCommonAdminApis(page: Page, overrides?: {
  rooms?: unknown[];
  boardRooms?: unknown[];
  onStayAction?: (body: Record<string, unknown>) => { status: number; body: unknown };
  onSaveRoom?: (body: Record<string, unknown>) => Promise<{ status: number; body: unknown }> | { status: number; body: unknown };
  clients?: unknown[];
}) {
  const defaultRooms = overrides?.rooms ?? [
    {
      id: 9,
      organisation_id: 35,
      organisation_location_id: 37,
      room_number: "101",
      room_name: null,
      room_type: "double",
      floor_number: 1,
      status: "reserved",
      capacity: { adults_allowed: 2, children_allowed: 1, total_guests: 3, extra_beds_allowed: 0 },
      pricing: { price_per_night: 1500, weekend_price: 0, price_per_hour: 0, extra_guest_charge: 0, tax_percentage: 12 },
      amenities: [],
      booking_rules: { room_code: "room-101" },
      guest: null,
      payment: null,
      booking: {
        booking_id: "BK-261205-0001",
        check_in: "2026-12-05",
        check_out: "2026-12-06",
        nights: 1,
        stays: [
          {
            booking_id: "BK-261205-0001",
            booking_guid: "guid-dec5",
            check_in: "2026-12-05",
            check_out: "2026-12-06",
            nights: 1,
            persons: 2,
            status: "reserved",
            closed: false,
            guest: { name: "Appointza", phone: "8270612215", email: "appointza@gmail.com" },
            payment: { total: 2000, paid: 0, balance: 2000 },
            package_ids: [],
          },
        ],
      },
      availability_state: "Reserved",
      has_active_booking: true,
      can_manage: true,
    },
  ];

  await page.route("**/api/**", async (route) => {
    const url = route.request().url();
    const method = route.request().method();
    const json = (item: unknown, status = 200) =>
      route.fulfill({ status, contentType: "application/json", body: JSON.stringify({ item }) });

    if (url.includes("/Organisation/Select") || url.includes("/Organisation/GetById")) {
      return json([{ id: 35, name: "Appointza Stay", organisation_type: "both", isactive: true, attributes_json: JSON.stringify({ catalog_offerings: ["services", "rooms"] }) }]);
    }
    if (url.includes("/OrganisationOnboarding/")) {
      return json({
        organisation_id: 35,
        is_complete: true,
        current_step: "complete",
        selected_offerings: ["services", "stay"],
        configured_offerings: ["services", "stay"],
        skipped_offerings: [],
        profile_complete: true,
        location_complete: true,
      });
    }
    if (url.includes("/OrganisationLocation/Select")) {
      return json([{ id: 37, organisationid: 35, name: "Main Branch", city: "Chennai", state: "TN", isactive: true }]);
    }
    if (url.includes("/OrganisationHospitalityContent/GetProfile")) {
      return json({
        organisation_id: 35,
        organisation_type: "both",
        property_type: "hotel",
        booking_type: "overnight",
        checkin_time: "14:00",
        checkout_time: "11:00",
        overnight_time_mode: "fixed",
        payment_policy: "Pay at property",
        cancellation_policy: "Free cancellation up to 24 hours before check-in.",
      });
    }
    if (url.includes("/OrganisationRoom/SelectStatusEvents")) {
      return json([]);
    }
    if (url.includes("/OrganisationRoom/GetStatusBoard")) {
      const rooms = overrides?.boardRooms ?? defaultRooms;
      return json({
        organisation_id: 35,
        today: todayIso(),
        as_of: todayIso(),
        rooms,
        floors: [{ floor_number: 1, label: "Floor 1", rooms }],
        status_summary: [{ value: "available", label: "Available", count: rooms.length }],
        occupancy_by_day: { "2026-12-05": 1 },
        available_count: 0,
        occupied_count: rooms.length,
      });
    }
    if (url.includes("/OrganisationRoom/Select")) {
      return json(overrides?.rooms ?? defaultRooms);
    }
    if (url.includes("/OrganisationRoom/Save") && method === "POST") {
      if (overrides?.onSaveRoom) {
        const payload = JSON.parse(route.request().postData() || "{}") as Record<string, unknown>;
        const res = await overrides.onSaveRoom(payload);
        return route.fulfill({ status: res.status, contentType: "application/json", body: JSON.stringify(res.body) });
      }
      return json(defaultRooms[0]);
    }
    if (url.includes("/OrganisationRoom/UpdateStayAction") && method === "POST") {
      const payload = JSON.parse(route.request().postData() || "{}") as Record<string, unknown>;
      if (overrides?.onStayAction) {
        const res = overrides.onStayAction(payload);
        return route.fulfill({ status: res.status, contentType: "application/json", body: JSON.stringify(res.body) });
      }
      return json(true);
    }
    if (url.includes("/Appoinment/SelectUniqueClients")) {
      return json(
        overrides?.clients ?? [
          {
            userid: 94,
            username: "Appointza Guest",
            mobile: "8270612215",
            city: "Chennai",
            is_room_customer: true,
            room_id: 9,
            room_number: "101",
            booking_reference: "BK-261205-0001",
            guest_email: "appointza@gmail.com",
          },
        ],
      );
    }
    if (url.includes("/Appoinment/SearchAppointmentsByMobile")) {
      return json([]);
    }
    if (url.includes("/Appoinment/SelectBookedAppoinment")) {
      return json([]);
    }
    if (url.includes("/ReferenceValue/Select")) {
      return json([]);
    }
    if (url.includes("/SupportTicket")) {
      return json([]);
    }
    return json([]);
  });
}

test.describe("Appointza Room & Customer QA E2E", () => {
  test("UC1, UC2, UC7: Bookings > Rooms loads blank-name / null-guest rooms without crash and enforces check-in & cancel rules", async ({ page }) => {
    await seedAdminSession(page);
    const futureCheckIn = futureIso(7);
    const futureCheckOut = futureIso(8);
    await mockCommonAdminApis(page, {
      boardRooms: [
        {
          id: 9,
          organisation_id: 35,
          organisation_location_id: 37,
          room_number: "101",
          room_name: null,
          room_type: "double",
          floor_number: 1,
          status: "reserved",
          capacity: { adults_allowed: 2, children_allowed: 1, total_guests: 3, extra_beds_allowed: 0 },
          pricing: { price_per_night: 1500, weekend_price: 0 },
          guest: null,
          payment: null,
          booking: {
            booking_id: "BK-FUTURE-1",
            check_in: futureCheckIn,
            check_out: futureCheckOut,
            nights: 1,
            stays: [
              {
                booking_id: "BK-FUTURE-1",
                booking_guid: "g-fut",
                check_in: futureCheckIn,
                check_out: futureCheckOut,
                nights: 1,
                persons: 2,
                status: "reserved",
                closed: false,
                guest: { name: "Appointza", phone: "8270612215" },
                payment: { total: 1500, paid: 0, balance: 1500 },
                package_ids: [],
              },
            ],
          },
          availability_state: "Reserved",
          has_active_booking: true,
          can_manage: true,
        },
        {
          id: 10,
          organisation_id: 35,
          organisation_location_id: 37,
          room_number: "102",
          room_name: "Old Checked Out Room",
          room_type: "suite",
          floor_number: 1,
          status: "cleaning",
          guest: null,
          payment: null,
          booking: {
            booking_id: "BK-OLD-1",
            check_in: todayIso(),
            check_out: futureIso(1),
            nights: 1,
            stays: [
              {
                booking_id: "BK-OLD-1",
                booking_guid: "g-old",
                check_in: todayIso(),
                check_out: futureIso(1),
                nights: 1,
                persons: 2,
                status: "checked_out",
                closed: true,
                guest: { name: "Past Guest", phone: "9111111111" },
                payment: { total: 2000, paid: 2000, balance: 0 },
                package_ids: [],
              },
            ],
          },
          availability_state: "Cleaning",
          has_active_booking: false,
          can_manage: true,
        },
      ],
    });

    await page.goto("/organization/appointments?kind=rooms");
    await expect(page.getByText("Something went wrong")).toHaveCount(0);
    await expect(page.getByText("Room 101")).toBeVisible();
    await expect(page.getByText("Room 102")).toBeVisible();
    await expect(page.getByText("Checked out", { exact: true })).toBeVisible();

    // UC2: future stay disables Check-in with date hint
    await page.getByRole("button", { name: "View customer details" }).first().click();
    await expect(page.getByText(/Check-in opens on/i)).toBeVisible();
    await expect(page.getByRole("button", { name: "Check-in" })).toBeDisabled();
    await page.keyboard.press("Escape");

    // UC7: checked-out stay shows disabled cancel with clear reason
    await page.getByRole("button", { name: "View customer details" }).nth(1).click();
    await expect(page.getByText("Checked-out bookings cannot be cancelled.")).toBeVisible();
    await expect(page.getByRole("button", { name: /Cancel booking/i })).toBeDisabled();
  });

  test("UC8, UC9, UC17, UC18: Room cards hide future guest today, editor shows booked + max guests, and save handles concurrency/errors", async ({ page }) => {
    await seedAdminSession(page);
    let saveCalls = 0;
    const futureRoom = {
      id: 9,
      organisation_id: 35,
      organisation_location_id: 37,
      room_number: "101",
      room_name: "Deluxe Room",
      room_type: "double",
      floor_number: 1,
      status: "reserved",
      capacity: { adults_allowed: 2, children_allowed: 1, total_guests: 3, extra_beds_allowed: 0 },
      pricing: { price_per_night: 1500, weekend_price: 2000, price_per_hour: 0, extra_guest_charge: 0, tax_percentage: 12 },
      amenities: [],
      booking_rules: { room_code: "room-101" },
      guest: { name: "Appointza", phone: "8270612215" },
      payment: { total: 2000, paid: 0, balance: 2000 },
      booking: {
        booking_id: "BK-FUTURE-9",
        check_in: futureIso(7),
        check_out: futureIso(8),
        nights: 1,
        stays: [
          {
            booking_id: "BK-FUTURE-9",
            booking_guid: "g-fut-9",
            check_in: futureIso(7),
            check_out: futureIso(8),
            nights: 1,
            persons: 2,
            status: "reserved",
            closed: false,
            guest: { name: "Appointza", phone: "8270612215" },
            payment: { total: 2000, paid: 0, balance: 2000 },
            package_ids: [],
          },
        ],
      },
    };
    await mockCommonAdminApis(page, {
      rooms: [futureRoom],
      boardRooms: [
        {
          ...futureRoom,
          status: "available",
          availability_state: "Available",
          guest: null,
          payment: null,
        },
      ],
      onSaveRoom: async () => {
        saveCalls++;
        return { status: 400, body: { error: "Weekday price must be positive." } };
      },
    });

    await page.goto("/organization/hospitality?section=rooms");
    await expect(page.getByText("Room 101")).toBeVisible({ timeout: 15_000 });
    // UC8: Today card should NOT say "Guest: Appointza" for future booking
    await expect(page.getByText("Guest: Appointza")).toHaveCount(0);
    await expect(page.getByText(/Upcoming stay:/)).toBeVisible();

    // UC9: Editor shows booked guests and max capacity together ("2 guests · max 3")
    await page.getByText("Room 101").click();
    await expect(page.getByText("2 guests · max 3")).toBeVisible();

    // UC18: API error surfaces clearly inside sheet without spinning forever
    await page.getByRole("button", { name: "Save Room" }).click();
    await expect(page.getByRole("alert")).toContainText("Weekday price must be positive.");
    expect(saveCalls).toBe(1);
  });

  test("UC6, UC13, UC15, UC20, UC22: Customer flows (Cancelled badge, weekend breakdown, Customers profile click, /dashboard role redirect)", async ({ page }) => {
    // 1) UC15: Admin clicks room-guest row in Customers -> opens profile without "Customer not found"
    await seedAdminSession(page);
    await mockCommonAdminApis(page);
    await page.goto("/organization/clients");
    await expect(page.getByText("Appointza Guest")).toBeVisible();
    await page.getByText("Appointza Guest").click();
    await expect(page.getByText("Customer not found")).toHaveCount(0);
    await expect(page.getByText("8270612215")).toBeVisible();

    // 2) UC22: /dashboard redirects org admin to /organization/dashboard
    await page.goto("/dashboard");
    await expect(page).toHaveURL(/\/organization\/dashboard/);

    // 3) Switch to customer session -> check /dashboard redirect, My Room Bookings Cancelled status, and /book weekend pricing
    const customerContext = await page.context();
    const customerPage = await customerContext.newPage();
    await seedCustomerSession(customerPage);
    await customerPage.route("**/api/**", async (route) => {
      const url = route.request().url();
      const json = (item: unknown) =>
        route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ item }) });

      if (url.includes("/GuestHospitalityBooking/MyBookings")) {
        return json([
          {
            booking_id: "BK-CANCEL-1",
            booking_guid: "g-c-1",
            organisation_id: 35,
            organisation_location_id: 37,
            organisation_name: "Appointza Stay",
            location_name: "Main",
            city: "Chennai",
            state: "TN",
            room_id: 9,
            room_number: "101",
            room_name: "Deluxe Room",
            room_type: "double",
            guest_name: "Appointza Guest",
            phone: "8270612215",
            email: "appointza@gmail.com",
            check_in: "2026-12-05",
            check_out: "2026-12-06",
            nights: 1,
            persons: 2,
            closed: true,
            status: "cancelled",
            total: 2000,
            paid: 0,
            balance: 2000,
            pay_at_property: true,
            can_cancel: false,
          },
        ]);
      }
      if (url.includes("/GuestHospitalityBooking/Index")) {
        return json({
          organisation: {
            id: 35,
            name: "Appointza Stay",
            location_id: 37,
            location_name: "Main",
            booking_type: "overnight",
            check_in_time: "14:00",
            check_out_time: "11:00",
            overnight_time_mode: "fixed",
            payment_policy: "Pay at property",
            cancellation_policy: "Free cancellation up to 24 hours before check-in.",
            packages: [],
            guest_services: [],
          },
          rooms: [
            {
              id: "room-101",
              room_number: "101",
              room_name: "Deluxe Room",
              room_type: "double",
              floor_number: 1,
              capacity: { total_guests: 3, extra_beds_allowed: 0 },
              pricing: { price_per_night: 1500, weekend_price: 2000, price_per_hour: 0 },
              available_for_dates: true,
            },
          ],
          packages: [],
        });
      }
      if (url.includes("/GuestHospitalityBooking/Quote")) {
        return json({
          booking_type: "overnight",
          nights: 3,
          duration: 3,
          duration_label: "3 nights",
          room_total: 5500,
          weekday_nights: 1,
          weekend_nights: 2,
          weekday_rate: 1500,
          weekend_rate: 2000,
          weekday_room_total: 1500,
          weekend_room_total: 4000,
          total: 5500,
          max_extra_beds: 0,
          max_persons: 3,
        });
      }
      if (url.includes("/Appoinment/SelectBookedAppoinment")) {
        return json([
          {
            id: 205,
            appoinmentdate: "2026-12-05T00:00:00",
            fromtime: "10:00:00",
            totime: "10:30:00",
            statuscode: "PENDING",
            organisationname: "Appointza Stay",
            organizationid: 35,
            organisationlocationid: 37,
            createdon: "2026-11-28T10:00:00Z",
            attributes: { servicelist: [{ id: 1, servicename: "Haircut", serviceprice: 200 }] },
          },
        ]);
      }
      return json([]);
    });

    // UC22: customer /dashboard redirects to /user/dashboard + UC20 formatted date "Sat, 5 Dec 2026" + booking ref
    await customerPage.goto("/dashboard");
    await expect(customerPage).toHaveURL(/\/user\/dashboard/);
    await expect(customerPage.getByText(/Sat, 5 Dec,? 2026/).first()).toBeVisible();
    await expect(customerPage.getByText("APT-205").first()).toBeVisible();

    // UC6: Cancelled room booking shows "Cancelled", not "Completed"
    await customerPage.goto("/user/my-room-bookings");
    await expect(customerPage.getByText("Cancelled", { exact: true })).toBeVisible();
    await expect(customerPage.getByText("Completed")).toHaveCount(0);

    // UC13: /book displays weekend pricing & breakdown
    await customerPage.goto("/book?organisationId=35&locationId=37&roomId=room-101&checkIn=2026-12-03&checkOut=2026-12-06");
    await expect(customerPage.getByText(/Up to .*₹1,500\/night · ₹2,000\/night \(Fri–Sun\)/)).toBeVisible();
    await expect(customerPage.getByText(/1 weekday night × ₹1,500/)).toBeVisible();
    await expect(customerPage.getByText(/2 weekend nights × ₹2,000 \(Fri–Sun\)/)).toBeVisible();
    await expect(customerPage.getByText("₹5,500").first()).toBeVisible();

    // UC14: User dashboard reflects room stays count and lists stays cleanly
    await customerPage.goto("/user/dashboard");
    await expect(customerPage.getByText("Room Stays").first()).toBeVisible();
    await expect(customerPage.getByText("My Room Stays")).toBeVisible();

    await customerPage.close();
  });

  test("UC5 and UC13: Customer profile stay rows open the exact booking and skip a newer cancelled stay", async ({ page }) => {
    await seedAdminSession(page);
    const profileRoom = {
      id: 9,
      organisation_id: 35,
      organisation_location_id: 37,
      room_number: "101",
      room_name: "Deluxe",
      room_type: "double",
      floor_number: 1,
      status: "available",
      capacity: { adults_allowed: 2, children_allowed: 0, total_guests: 2, extra_beds_allowed: 0 },
      pricing: { price_per_night: 1500, weekend_price: 0 },
      guest: null,
      payment: null,
      booking: {
        booking_id: "",
        check_in: "",
        check_out: "",
        nights: 0,
        stays: [
          {
            booking_id: "BK-COMPLETED",
            check_in: "2026-11-28",
            check_out: "2026-11-29",
            nights: 1,
            status: "checked_out",
            closed: true,
            guest: { name: "Appointza Guest", phone: "8270612215" },
            checked_out_at: "2026-11-29T05:53:00Z",
          },
          {
            booking_id: "BK-CANCELLED",
            check_in: "2026-12-10",
            check_out: "2026-12-11",
            nights: 1,
            status: "cancelled",
            closed: true,
            guest: { name: "Appointza Guest", phone: "8270612215" },
          },
        ],
      },
    };
    await mockCommonAdminApis(page, { rooms: [profileRoom], boardRooms: [profileRoom] });

    await page.goto("/organization/clients");
    await page.getByText("Appointza Guest").click();
    const latestStay = page.getByText("Latest stay").locator("..").locator("..");
    await expect(latestStay).toContainText("Sat, 28 Nov 2026");
    await expect(latestStay).toContainText("Completed");

    const detailsButtons = page.getByRole("button", { name: "Details", exact: true });
    await expect(detailsButtons).toHaveCount(2);
    await detailsButtons.nth(0).click();
    await expect(page.getByRole("dialog").getByText("Ref BK-CANCELLED", { exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Close" }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    await detailsButtons.nth(1).click();
    await expect(page.getByRole("dialog").getByText("Ref BK-COMPLETED", { exact: true })).toBeVisible();
  });

  test("Admin dashboard date presets, room validation, cleaning counts & new stay modal work cleanly", async ({ browser }) => {
    const ctx = await browser.newContext();
    const page = await ctx.newPage();
    await seedAdminSession(page);

    let dashboardCallCount = 0;
    let createStayCalls = 0;
    let otpOrSmsCalls = 0;
    const quotedRoomIds: string[] = [];
    await page.route("**/*", async (route) => {
      const req = route.request();
      const url = req.url();
      if (!url.includes("/api/")) return route.continue();
      if (/otp|sms/i.test(url)) otpOrSmsCalls++;
      const json = (item: unknown) =>
        route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({ item, error: "" }),
        });

      if (url.includes("/Organisation/Select") || url.includes("/Organisation/GetById")) {
        return json([
          {
            id: 35,
            name: "Appointza Stay",
            organisation_type: "both",
            isactive: true,
            attributes_json: JSON.stringify({ catalog_offerings: ["services", "rooms"] }),
          },
        ]);
      }
      if (url.includes("/OrganisationOnboarding/")) {
        return json({
          organisation_id: 35,
          is_complete: true,
          current_step: "complete",
          selected_offerings: ["services", "stay"],
          configured_offerings: ["services", "stay"],
          skipped_offerings: [],
          profile_complete: true,
          location_complete: true,
        });
      }
      if (url.includes("/OrganisationLocation/SelectOrganisationDashboardStats")) {
        dashboardCallCount++;
        return json({
          totalappointments: 2,
          confirmedcount: 1,
          completedcount: 1,
          pendingcount: 0,
          cancelledcount: 0,
          totalrevenue: 0,
          booked_value: 101,
          outstanding_due: 101,
          trend_last_7_days: [],
          status_breakdown: [],
          revenue_by_week_this_month: [],
        });
      }
      if (url.includes("/OrganisationLocation/Select")) {
        return json([{ id: 37, organisationid: 35, name: "Main Branch", isactive: true }]);
      }
      if (url.includes("/OrganisationHospitalityContent/GetProfile")) {
        return json({ organisation_id: 35, organisation_type: "both" });
      }
      if (url.includes("/OrganisationRoom/GetStatusBoard")) {
        return json({
          organisation_id: 35,
          available_count: 1,
          reserved_count: 0,
          checked_in_count: 0,
          cleaning_count: 1,
          maintenance_count: 0,
          occupied_count: 0,
          occupancy_by_day: {},
          rooms: [
            {
              id: 9,
              organisation_id: 35,
              organisation_location_id: 37,
              room_number: "101",
              room_name: "Deluxe Room",
              room_type: "double",
              floor_number: 1,
              status: "cleaning",
              availability_state: "Cleaning",
              pricing: { price_per_night: 101, weekend_price: 0 },
              capacity: { adults_allowed: 2, children_allowed: 0, total_guests: 2, extra_beds_allowed: 0 },
              booking: { stays: [] },
            },
          ],
        });
      }
      if (url.includes("/OrganisationRoom/Select") && !url.includes("Events")) {
        return json([
          {
            id: 9,
            organisation_id: 35,
            organisation_location_id: 37,
            room_number: "101",
            room_name: "Deluxe Room",
            room_type: "double",
            floor_number: 1,
            status: "available",
            pricing: { price_per_night: 101, weekend_price: 0 },
            capacity: { adults_allowed: 2, children_allowed: 0, total_guests: 2, extra_beds_allowed: 0 },
          },
        ]);
      }
      if (url.includes("/GuestHospitalityBooking/Quote")) {
        const quoteUrl = new URL(url);
        quotedRoomIds.push(quoteUrl.searchParams.get("roomId") || "");
        if (quoteUrl.searchParams.get("checkIn") === "2026-12-05") {
          return route.fulfill({
            status: 400,
            contentType: "application/json",
            body: JSON.stringify({ error: "Room is already booked for overlapping dates." }),
          });
        }
        return json({
          booking_type: "overnight",
          nights: 1,
          duration_label: "1 night",
          weekend_nights: 1,
          weekend_rate: 101,
          weekend_rate_fallback: true,
          total: 101,
        });
      }
      if (url.includes("/OrganisationRoom/AdminCreateStay")) {
        createStayCalls++;
        return json({ booking_id: "BK-ADMIN-1", status: "reserved" });
      }
      return json([]);
    });

    await page.goto("/organization/dashboard");
    await expect(page.getByText("Revenue collected")).toBeVisible();
    await expect(page.getByText("Booked value")).toBeVisible();
    await expect(page.getByText("₹101").first()).toBeVisible();
    const callsBeforePreset = dashboardCallCount;
    await page.getByRole("button", { name: "Today" }).click();
    await expect.poll(() => dashboardCallCount).toBeGreaterThan(callsBeforePreset);

    await page.goto("/organization/appointments?kind=rooms");
    await expect(page.getByText("1 cleaning")).toBeVisible();
    await expect(page.getByText("occupied / reserved")).toHaveCount(0);
    await page.getByRole("button", { name: "New stay" }).click();
    await expect(page.getByText("New room stay")).toBeVisible();
    const createStayButton = page.getByRole("button", { name: "Create stay" });
    await expect(createStayButton).toBeDisabled();
    await page.locator('input[type="date"]').nth(0).fill("2026-12-05");
    await page.locator('input[type="date"]').nth(1).fill("2026-12-06");
    await expect(page.getByRole("alert")).toContainText("Room is already booked");
    await expect(createStayButton).toBeDisabled();
    // The following night is back-to-back with the booked stay and remains available.
    await page.locator('input[type="date"]').nth(0).fill("2026-12-06");
    await page.locator('input[type="date"]').nth(1).fill("2026-12-07");
    await expect(page.getByText(/Estimated total/)).toBeVisible();
    await page.getByPlaceholder("10-digit mobile").fill("8270612215");
    await page.getByPlaceholder("Full name").fill("Appointza");
    await expect(createStayButton).toBeEnabled();
    await createStayButton.click();
    await expect.poll(() => createStayCalls).toBe(1);
    expect(quotedRoomIds).toContain("9");
    expect(otpOrSmsCalls).toBe(0);

    await page.close();
  });

  test("UC4-UC16: Checkout locks bookingId, IST steps, clean ₹/· booking, customer counts, no-show, validation & staff privacy", async ({ browser }) => {
    test.setTimeout(60_000);
    // 1) UC4, UC5, UC7, UC12: Room details stays locked on BK-261128-8543 after checkout, shows IST steps + clean multi-stay spacing
    const adminCtx = await browser.newContext();
    const adminPage = await adminCtx.newPage();
    await seedAdminSession(adminPage);

    let checkedOut = false;
    let checkoutRequestBookingId = "";
    let savedRoomCount = 0;
    let savedRoomPrice = 1500;
    const stayEvents = [
      {
        id: 1,
        booking_id: "BK-261128-8543",
        from_status: "reserved",
        to_status: "occupied",
        event_type: "checkin",
        changed_by_name: "Owner",
        occurred_at: "2026-11-28T11:30:00Z",
      },
    ];

    await adminPage.route("**/api/**", async (route) => {
      const url = route.request().url();
      const json = (item: unknown, status = 200) =>
        route.fulfill({ status, contentType: "application/json", body: JSON.stringify({ item, error: "" }) });

      if (url.includes("/Organisation/Select") || url.includes("/Organisation/GetById")) {
        return json([{ id: 35, name: "Appointza Stay", organisation_type: "both", isactive: true, attributes_json: JSON.stringify({ catalog_offerings: ["services", "rooms"] }) }]);
      }
      if (url.includes("/OrganisationLocation/Select")) {
        return json([{ id: 37, organisationid: 35, name: "Main Branch", isactive: true }]);
      }
      if (url.includes("/OrganisationOnboarding/")) {
        return json({
          organisation_id: 35,
          is_complete: true,
          current_step: "complete",
          selected_offerings: ["services", "rooms"],
          configured_offerings: ["services", "rooms"],
          skipped_offerings: [],
        });
      }
      if (url.includes("/OrganisationHospitalityContent/GetProfile")) {
        return json({ organisation_id: 35, organisation_type: "both" });
      }
      if (url.includes("/OrganisationRoom/SelectStatusEvents")) {
        const request = JSON.parse(route.request().postData() || "{}") as {
          item?: { booking_id?: string };
          booking_id?: string;
        };
        const body = request.item || request;
        if (body.booking_id === "BK-261128-2901") {
          return json([{ id: 90, booking_id: "BK-261128-2901", to_status: "checkout_pending", event_type: "checkout", changed_by_name: "System", occurred_at: "2026-11-28T06:00:00" }]);
        }
        return json(stayEvents);
      }
      if (url.includes("/OrganisationRoom/UpdateStayAction")) {
        const request = JSON.parse(route.request().postData() || "{}") as {
          item?: { booking_id?: string };
        };
        checkoutRequestBookingId = request.item?.booking_id || "";
        checkedOut = true;
        stayEvents.push({
          id: 2,
          booking_id: "BK-261128-8543",
          from_status: "occupied",
          to_status: "cleaning",
          event_type: "checkout",
          changed_by_name: "Owner",
          occurred_at: "2026-11-28T17:53:00Z",
        });
        return json(true);
      }
      if (url.includes("/OrganisationRoom/GetStatusBoard")) {
        const stays = [
          {
            booking_id: "BK-261128-2901",
            check_in: "2026-11-28",
            check_out: "2026-11-29",
            nights: 1,
            status: "checked_out",
            closed: true,
            guest: { name: "Older Guest", phone: "9000000001" },
            checked_in_at: "2026-11-28T05:30:00Z",
            checked_in_by: "Owner",
            checked_out_at: "2026-11-28T06:00:00",
            checked_out_by: "System",
          },
          {
            booking_id: "BK-261128-8543",
            check_in: "2026-11-28",
            check_out: "2026-11-29",
            nights: 1,
            status: checkedOut ? "checked_out" : "checked_in",
            closed: checkedOut,
            guest: { name: "Latest Guest", phone: "9000000002" },
            checked_in_at: "2026-11-28T11:30:00Z",
            checked_in_by: "Owner",
            checked_out_at: checkedOut ? "2026-11-28T17:53:00Z" : "",
            checked_out_by: checkedOut ? "Owner" : "",
          },
        ];
        return json({
          organisation_id: 35,
          available_count: 0,
          occupied_count: checkedOut ? 0 : 1,
          cleaning_count: checkedOut ? 1 : 0,
          rooms: [
            {
              id: 9,
              organisation_id: 35,
              organisation_location_id: 37,
              room_number: "101",
              room_name: "Deluxe",
              floor_number: 1,
              status: checkedOut ? "cleaning" : "occupied",
              availability_state: checkedOut ? "Cleaning" : "Occupied",
              can_manage: true,
              guest: { name: "Latest Guest", phone: "9000000002" },
              booking: {
                booking_id: checkedOut ? "BK-261128-2901" : "BK-261128-8543",
                check_in: "2026-11-28",
                check_out: "2026-11-29",
                nights: 1,
                stays,
              },
            },
          ],
        });
      }
      if (url.includes("/OrganisationRoom/Save")) {
        savedRoomCount++;
        const request = JSON.parse(route.request().postData() || "{}") as {
          item?: { pricing?: { price_per_night?: number } };
        };
        const payload = request.item || {};
        savedRoomPrice = Number(payload.pricing?.price_per_night || 0);
        return json({ ...payload, id: 9 });
      }
      if (url.includes("/OrganisationRoom/Select")) {
        return json([
          {
            id: 9,
            organisation_id: 35,
            organisation_location_id: 37,
            room_number: "101",
            room_name: "Deluxe",
            floor_number: 1,
            status: "available",
            pricing: { price_per_night: savedRoomPrice, weekend_price: 0 },
            capacity: { adults_allowed: 2, children_allowed: 0, total_guests: 2, extra_beds_allowed: 0 },
          },
        ]);
      }
      if (url.includes("/Users/LookupForStaffInvite")) {
        const body = JSON.parse(route.request().postData() || "{}") as { item?: { mobile?: string } };
        if (body?.item?.mobile === "9000000003") {
          return json({
            exists: true,
            can_invite: true,
            belongs_to_other_organisation: false,
            userid: 44,
            display_name: "M*** N***",
            email: "m***@personal.com",
            mobile: "9000000003",
            message: "Name and email hidden",
          });
        }
        return json({
          exists: true,
          can_invite: true,
          belongs_to_other_organisation: false,
          userid: 55,
          display_name: "Ravi Verma",
          email: "ravi@ourorg.com",
          mobile: "9000000004",
          message: "Staff member",
        });
      }
      return json([]);
    });

    await adminPage.goto("/organization/appointments?kind=rooms");
    await adminPage.getByRole("button", { name: "View customer details" }).click();
    const detailsPanel = adminPage.getByRole("dialog");
    await expect(detailsPanel.getByText("Ref BK-261128-8543")).toBeVisible();
    await detailsPanel.getByRole("button", { name: "Check-out", exact: true }).click();
    // Must stay pinned to 8543, NOT flip to 2901, and display IST (11:23 pm) not UTC (05:53 pm)
    await expect.poll(() => checkoutRequestBookingId).toBe("BK-261128-8543");
    await expect(detailsPanel.getByText("Ref BK-261128-8543")).toBeVisible();
    const stayFunnel = detailsPanel.getByRole("heading", { name: "Stay funnel" }).locator("..").locator("ol");
    await expect(stayFunnel).toContainText("5:00 PM");
    await expect(stayFunnel).toContainText("11:23 PM");
    // Click older stay 2901 -> loads backfilled checkout step with IST time
    await adminPage.getByRole("button", { name: /BK-261128-2901/ }).click();
    await expect(detailsPanel.getByText("Ref BK-261128-2901")).toBeVisible();
    await expect(detailsPanel.getByText(/11:30/).first()).toBeVisible();

    // UC11 & UC14: Invalid price disables Save Room; valid price saves cleanly & closes sheet
    await adminPage.goto("/organization/hospitality?section=rooms");
    await adminPage.getByRole("button", { name: /Edit room/i }).click();
    const adultsInput = adminPage.getByText("Adults Allowed *", { exact: true }).locator("..").locator("input");
    await adultsInput.fill("0");
    await expect(adminPage.getByText(/at least 1 adult/i)).toBeVisible();
    await expect(adminPage.getByRole("button", { name: "Save Room" })).toBeDisabled();
    await adultsInput.fill("2");
    const weekdayInput = adminPage.getByText("Weekday Price (₹ / night) *", { exact: true }).locator("..").locator("input");
    await weekdayInput.fill("-50");
    await expect(adminPage.getByText(/at least ₹1/i)).toBeVisible();
    await expect(adminPage.getByRole("button", { name: "Save Room" })).toBeDisabled();
    await weekdayInput.fill("1600");
    await expect(adminPage.getByRole("button", { name: "Save Room" })).toBeEnabled();
    await adminPage.getByRole("button", { name: "Save Room" }).click();
    await expect.poll(() => savedRoomCount).toBe(1);
    await expect(adminPage.getByText("Room saved successfully.", { exact: true })).toBeVisible({ timeout: 1000 });
    await expect(adminPage.getByRole("button", { name: "Save Room" })).toHaveCount(0);
    await expect(adminPage.getByText("₹1,600/night")).toBeVisible();

    for (const [index, price] of [1700, 1800].entries()) {
      const expectedSaveCount = index + 2;
      await adminPage.getByRole("button", { name: /Edit room/i }).click();
      await weekdayInput.fill(String(price));
      await adminPage.getByRole("button", { name: "Save Room" }).click();
      await expect.poll(() => savedRoomCount).toBe(expectedSaveCount);
      await expect(adminPage.getByText("Room saved successfully.", { exact: true })).toBeVisible({ timeout: 1000 });
      await expect(adminPage.getByRole("button", { name: "Save Room" })).toHaveCount(0);
      await expect(adminPage.getByText(`₹${price.toLocaleString("en-IN")}/night`)).toBeVisible();
    }
    expect(savedRoomCount).toBe(3);

    // UC16: Staff lookup masks external user & reveals member without OTP
    await adminPage.goto("/organization/staff");
    await adminPage.getByRole("tab", { name: /Add Staff/i }).click();
    await adminPage.getByPlaceholder("Enter mobile number...").fill("9000000003");
    await adminPage.getByRole("button", { name: "Search" }).click();
    await expect(adminPage.getByText("M*** N***")).toBeVisible();
    await expect(adminPage.getByText("m***@personal.com")).toBeVisible();

    // UC8 & UC9 & UC10: Customer appointment ₹1/· encoding + dashboard counts + past No-show
    const userCtx = await browser.newContext();
    const userPage = await userCtx.newPage();
    await seedCustomerSession(userPage);
    await userPage.route("**/api/**", async (route) => {
      const url = route.request().url();
      const lowerUrl = url.toLowerCase();
      const json = (item: unknown) =>
        route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ item, error: "" }) });
      if (url.includes("/Organisation/Select")) return json([{ id: 35, name: "Salon One", isactive: true }]);
      if (url.includes("/OrganisationLocation/Select")) return json([{ id: 37, name: "Main", isactive: true }]);
      if (lowerUrl.includes("/organisationservices/select")) return json([{ id: 1, Servicename: "Quick Trim", prize: 1, offerprize: 1, timetaken: 15, isactive: true }]);
      if (lowerUrl.includes("/organisationservicetiming/select")) return json([{ id: 1, fromtime: "10:00:00", totime: "10:30:00", isBooked: false }]);
      if (url.includes("/Appoinment/SelectBookedAppoinment")) {
        return json([
          { id: 1, statuscode: "COMPLETED", appoinmentdate: "2026-11-10T00:00:00", createdon: "2026-11-10T00:00:00", fromtime: "10:00:00", totime: "10:30:00", organisationname: "S1" },
          { id: 2, statuscode: "CONFIRMED", appoinmentdate: "2026-12-10T00:00:00", createdon: "2026-11-10T00:00:00", fromtime: "10:00:00", totime: "10:30:00", organisationname: "S1" },
          { id: 3, statuscode: "CANCELLED", appoinmentdate: "2026-11-10T00:00:00", createdon: "2026-11-10T00:00:00", fromtime: "10:00:00", totime: "10:30:00", organisationname: "S1" },
        ]);
      }
      if (url.includes("/GuestHospitalityBooking/MyBookings")) {
        return json([
          { booking_id: "BK-260929-4352", room_id: 9, room_number: "101", check_in: "2026-09-29", check_out: "2026-09-30", status: "reserved", closed: false, can_cancel: false, nights: 1, total: 101 },
          { booking_id: "BK-COMP", room_id: 9, room_number: "101", check_in: "2026-11-01", check_out: "2026-11-02", status: "checked_out", closed: true, nights: 1, total: 101 },
        ]);
      }
      return json([]);
    });

    await userPage.goto("/user/dashboard");
    await expect(userPage.getByText("Active / Upcoming")).toBeVisible();
    await expect(userPage.getByText("No-show").first()).toBeVisible();
    await userPage.goto("/user/my-room-bookings");
    await expect(userPage.getByText("No-show")).toBeVisible();
    await expect(userPage.getByText("Free cancellation ended")).toHaveCount(0);

    await userPage.goto("/book-appointment/35/37");
    await expect(userPage.getByText("₹1").first()).toBeVisible();
    await expect(userPage.getByText(mojibakeRupee)).toHaveCount(0);
    await expect(userPage.getByText(mojibakeMiddleDot)).toHaveCount(0);

    await adminCtx.close();
    await userCtx.close();
  });
});
