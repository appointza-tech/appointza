const { chromium } = require("@playwright/test");
(async () => {
  let browser;
  try { browser = await chromium.launch(); } catch { browser = await chromium.launch({ channel: "msedge" }); }
  const page = await browser.newPage({ viewport: { width: 1100, height: 900 } });
  await page.route("**/*", route => {
    const u = new URL(route.request().url());
    if (u.hostname === "localhost" && u.port === "8099" && !u.pathname.startsWith("/api/")) return route.continue();
    return route.abort();
  });
  await page.goto("http://localhost:8099/__campaign_test/index.html");
  await page.getByText("Who should receive this message?").waitFor();
  await page.getByRole("button", { name: "Automatic follow-ups" }).click();
  await page.waitForTimeout(1500);
  console.log(await page.locator("nav").innerText());
  console.log(await page.locator('nav [aria-current="page"]').innerText());
  console.log(await page.getByRole("combobox").allInnerTexts());
  await page.screenshot({ path: require("path").join(require("os").tmpdir(), "campaign-debug.png") });
  await browser.close();
})().catch(e => { console.error(e); process.exit(1); });
