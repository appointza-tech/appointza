const { chromium } = require("@playwright/test");
const assert = require("assert");
const path = require("path");
const os = require("os");

(async () => {
  let browser;
  try { browser = await chromium.launch(); }
  catch { browser = await chromium.launch({ channel: "msedge" }); }
  const errors = [];
  try {
    for (const [name, width, height, route] of [
      ["desktop", 1440, 900, "/organization/dashboard"],
      ["crm", 1280, 800, "/organization/crm/whatsapp-campaigns"],
      ["small", 1024, 768, "/organization/crm/whatsapp-campaigns"],
      ["tablet", 900, 800, "/organization/dashboard"],
      ["mobile", 390, 844, "/organization/crm/whatsapp-campaigns"],
      ["onboarding", 1280, 800, "/organization/dashboard?onboarding=1"],
      ["onboarding-mobile", 390, 844, "/organization/dashboard?onboarding=1"],
    ]) {
      const page = await browser.newPage({ viewport: { width, height } });
      page.setDefaultTimeout(10000);
      page.on("pageerror", e => errors.push(`${name}: ${e.message}`));
      await page.route("**/*", r => {
        const u = new URL(r.request().url());
        if (u.hostname === "localhost" && u.port === "8099" && !u.pathname.startsWith("/api/")) return r.continue();
        return r.abort();
      });
      await page.goto("http://localhost:8099" + route);
      const open = page.getByRole("button", { name: "Open AI Assistant" }).filter({ visible: true });
      await open.waitFor();
      assert.equal(await page.getByRole("button", { name: "Open Appointza assistant" }).count(), 0);
      assert.equal(await page.getByRole("dialog", { name: "Appointza Assistant" }).count(), 0);

      const checkSend = async () => {
        await page.waitForTimeout(500);
        if (name.startsWith("onboarding")) return;
        const ok = await page.evaluate(() => {
          const b = document.getElementById("campaign-send");
          const r = b.getBoundingClientRect();
          return document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2) === b;
        });
        assert(ok, `${name}: send button is covered`);
      };
      await checkSend();
      await open.click();
      const dialog = page.getByRole("dialog", { name: "Appointza Assistant" });
      await dialog.waitFor();
      await page.waitForTimeout(600);
      if (width >= 1024) {
        await checkSend();
        const sidebar = await page.locator("aside").boundingBox();
        const panel = await dialog.boundingBox();
        assert(Math.abs(panel.x - (sidebar.x + sidebar.width)) <= 2, `${name}: panel not beside sidebar`);
      }
      await dialog.getByPlaceholder("Ask anything about Appointza…").fill("Hello");
      await dialog.getByRole("button", { name: "Send", exact: true }).click();
      await dialog.getByText("This is a test assistant response.").waitFor();
      await page.waitForTimeout(300);
      await page.screenshot({ path: path.join(os.tmpdir(), `assistant-${name}.png`) });
      await dialog.getByRole("button", { name: "Close", exact: true }).click();
      await dialog.waitFor({ state: "hidden" });
      await checkSend();

      await open.click();
      await dialog.waitFor();
      await dialog.getByText("This is a test assistant response.").waitFor();
      await page.keyboard.press("Escape");
      await dialog.waitFor({ state: "hidden" });

      if (name === "desktop") {
        await open.click();
        await page.getByRole("button", { name: "Expand sidebar" }).click();
        await dialog.waitFor({ state: "hidden" });
        await page.waitForTimeout(500);
        await open.click();
        await page.waitForTimeout(500);
        await checkSend();
      }
      console.log("passed", name);
      await page.close();
    }
    assert.deepEqual(errors, []);
  } finally {
    await browser.close();
  }
})().catch(e => { console.error(e); process.exit(1); });
