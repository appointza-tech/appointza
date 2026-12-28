const { chromium } = require("@playwright/test");
const assert = require("assert");
const path = require("path");
const os = require("os");

(async () => {
  let browser;
  try {
    browser = await chromium.launch({ headless: true });
  } catch {
    browser = await chromium.launch({ headless: true, channel: "msedge" });
  }
  const context = await browser.newContext({ viewport: { width: 1100, height: 900 } });
  const page = await context.newPage();
  const errors = [];
  page.on("pageerror", e => errors.push(e.message));
  await page.route("**/*", route => {
    const u = new URL(route.request().url());
    if (u.hostname === "localhost" && u.port === "8099" && !u.pathname.startsWith("/api/")) return route.continue();
    return route.abort();
  });
  let accept = true;
  const dialogs = [];
  page.on("dialog", async d => { dialogs.push(d.message()); if (accept) await d.accept(); else await d.dismiss(); });

  const url = "http://localhost:8099/__campaign_test/index.html";
  const shot = name => page.screenshot({ path: path.join(os.tmpdir(), `campaign-${name}.png`) });
  const btn = name => page.getByRole("button", { name, exact: typeof name === "string" });

  await page.goto(url);
  await page.getByText("Who should receive this message?").waitFor();
  assert(await btn(/Next: choose message/).isDisabled());
  await page.getByLabel("Search contacts").fill("Priya");
  await page.getByRole("checkbox").check();
  await page.getByLabel("Search contacts").fill("");
  await page.getByRole("checkbox", { name: /Arun/ }).check();
  await page.getByRole("checkbox", { name: /Ravi/ }).check();
  await page.getByLabel("Preview for").selectOption("2");
  assert((await page.getByLabel("Message preview").innerText()).includes("Hill View Stay"));
  await page.getByLabel("Preview for").selectOption("1");
  await shot("desktop-1");

  await btn(/Next: choose message/).click();
  await page.getByText("What would you like to send?").waitFor();
  await page.getByRole("button", { name: /Appointment confirmation/ }).click();
  assert((await page.getByLabel("Message preview").innerText()).includes("appointment is confirmed"));
  await page.getByRole("button", { name: /Homestay introduction/ }).click();
  await shot("desktop-2");

  await btn(/Next: review & send/).click();
  await page.getByText("Review before sending").waitFor();
  assert(await btn("Send to 1 person").isEnabled());
  await page.getByRole("checkbox", { name: /These people agreed/ }).check();
  await btn("Send to 2 people").waitFor();
  await shot("desktop-3");

  await btn("Message history").click().catch(async () => {
    await page.getByRole("button", { name: /Message history/ }).click();
  });
  await page.getByRole("heading", { name: "Message history" }).waitFor();
  await btn("New message").click();
  await page.getByText("Review before sending").waitFor();

  accept = false;
  await btn("Send to 2 people").click();
  assert.equal((await page.evaluate(() => window.testCalls)).filter(c => c.name === "create").length, 0);
  accept = true;

  await page.evaluate(() => { window.failValidate = true; });
  await btn("Send to 2 people").click();
  await page.getByRole("alert").getByText("Template is unavailable.").waitFor();
  assert.equal((await page.evaluate(() => window.testCalls)).filter(c => c.name === "send").length, 0);
  await page.evaluate(() => { window.failValidate = false; });

  await btn("Send to 2 people").click();
  await page.getByRole("heading", { name: "Message history" }).waitFor();
  await page.getByRole("status").waitFor();
  const calls = await page.evaluate(() => window.testCalls);
  assert.equal(calls.filter(c => c.name === "send").length, 1);
  const created = calls.filter(c => c.name === "create").pop().data;
  assert.deepEqual(created.audience.enquiry_ids, [1, 2, 4]);
  assert.equal(created.message_template_id, 1);
  assert.equal(created.audience.attested_marketing_consent, true);

  await page.locator("article").filter({ hasText: "All leads" }).getByRole("button", { name: "View recipient details" }).click();
  await page.getByText("Message could not be delivered.").waitFor();
  await shot("history");
  await page.locator("article").filter({ hasText: "Appointment confirmation" }).getByRole("button", { name: "Stop sending" }).click();
  await page.getByText("Stopped", { exact: true }).waitFor();
  await page.getByLabel("Filter message history").selectOption("sent");
  assert.equal(await page.locator("article").count(), 1);

  await btn("Automatic follow-ups").click();
  await page.getByRole("heading", { name: "Automatic follow-ups" }).waitFor();
  await shot("followups");

  await btn("New message").click();
  await page.getByRole("button", { name: /^Customers/ }).click();
  await btn(/Next: choose message/).click();
  await btn(/Next: review & send/).click();
  await page.getByText("No contacts were found in this group. Change the recipients to continue.").waitFor();
  assert(await btn("Send now").isDisabled());

  await btn("Back").click();
  await btn("Back").click();
  await page.getByRole("button", { name: /^New leads/ }).click();
  await page.getByLabel("Narrow down this group (optional)").fill("Priya");
  await btn(/Next: choose message/).click();
  await page.evaluate(() => { window.failPreview = true; });
  await btn(/Next: review & send/).click();
  await page.getByRole("alert").waitFor();
  await page.evaluate(() => { window.failPreview = false; });
  await btn(/Next: review & send/).click();
  await page.getByText("Review before sending").waitFor();

  await page.setViewportSize({ width: 390, height: 844 });
  await shot("mobile-review");
  const overflow = await page.evaluate(() => {
    const el = document.querySelector(".overflow-y-auto");
    return { doc: document.documentElement.scrollWidth, width: innerWidth, inner: el.scrollWidth, client: el.clientWidth };
  });
  assert(overflow.doc <= overflow.width && overflow.inner <= overflow.client + 1, JSON.stringify(overflow));
  await btn("Back").click();
  await btn("Back").click();
  await page.getByRole("button", { name: /^Choose specific people/ }).click();
  await page.waitForTimeout(500);
  assert.equal(await page.getByRole("button", { name: /^Choose specific people/ }).getAttribute("aria-pressed"), "true");
  await shot("mobile-1");

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(url + "?scenario=disconnected");
  await page.getByText("Connect your WhatsApp account").waitFor();
  await page.goto(url + "?scenario=notemplates");
  await page.getByRole("button", { name: /^All leads/ }).click();
  await btn(/Next: choose message/).click();
  await page.getByText(/No approved messages yet/).waitFor();
  assert(await btn(/Next: review & send/).isDisabled());

  await page.goto(url + "?scenario=multiple");
  await page.getByLabel("Send from").selectOption("2");
  await page.getByRole("button", { name: /^All leads/ }).click();
  await btn(/Next: choose message/).click();
  await page.locator('button[title="service_update"]').waitFor();
  assert.equal(await page.getByRole("button", { name: /Homestay introduction/ }).count(), 0);

  await page.goto(url + "?scenario=empty");
  await page.getByRole("button", { name: /Message history/ }).click();
  await page.getByText("You haven't sent any campaigns yet.").waitFor();

  assert.deepEqual(errors, []);
  console.log("All browser checks passed", { dialogs, overflow });
  await browser.close();
})().catch(e => { console.error(e); process.exit(1); });
