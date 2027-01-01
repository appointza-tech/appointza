import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";

const pageSource = readFileSync(
  resolve(process.cwd(), "src/pages/DeleteAccount.tsx"),
  "utf8",
);
const appSource = readFileSync(resolve(process.cwd(), "src/App.tsx"), "utf8");
const seoRoutesSource = readFileSync(
  resolve(process.cwd(), "scripts/marketing-seo-routes.mjs"),
  "utf8",
);
const sitemapSource = readFileSync(
  resolve(process.cwd(), "public/sitemap.xml"),
  "utf8",
);

describe("Delete account Play compliance", () => {
  it("uses developer@appointza.com for deletion requests", () => {
    expect(pageSource).toContain('const SUPPORT_EMAIL = "developer@appointza.com"');
    expect(pageSource).toContain("mailto:${SUPPORT_EMAIL}");
    expect(pageSource).not.toMatch(/SUPPORT_EMAIL\s*=\s*"appointza@gmail\.com"/);
  });

  it("exposes /delete-account and redirects /deleteaccount", () => {
    expect(appSource).toContain(
      '<Route path="/delete-account" element={<DeleteAccount />} />',
    );
    expect(appSource).toContain(
      '<Route path="/deleteaccount" element={<Navigate to="/delete-account" replace />} />',
    );
  });

  it("is included in marketing SEO prerender routes and sitemap", () => {
    expect(seoRoutesSource).toContain('path: "/delete-account"');
    expect(seoRoutesSource).toContain("developer@appointza.com");
    expect(sitemapSource).toContain("https://appointza.com/delete-account");
  });
});
