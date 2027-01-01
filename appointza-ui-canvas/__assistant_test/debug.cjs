const { chromium } = require("@playwright/test");
(async () => {
 let browser;
 try { browser = await chromium.launch(); } catch { browser = await chromium.launch({channel:"msedge"}); }
 const page = await browser.newPage({viewport:{width:1280,height:800}});
 await page.route("**/*", r => {
   const u = new URL(r.request().url());
   if (u.hostname === "localhost" && u.port === "8099" && !u.pathname.startsWith("/api/")) return r.continue();
   return r.abort();
 });
 await page.goto("http://localhost:8099/organization/crm/whatsapp-campaigns");
 await page.waitForTimeout(1500);
 await page.getByRole("button", {name:"Open AI Assistant"}).click();
 await page.waitForTimeout(1500);
 console.log(await page.evaluate(() => {
   const b=document.getElementById("campaign-send");
   const r=b.getBoundingClientRect();
   return {rect:r.toJSON(), top:document.elementFromPoint(r.left+r.width/2,r.top+r.height/2)?.outerHTML.slice(0,500)};
 }));
 await browser.close();
})();
