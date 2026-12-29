/**
 * Post-Vite build: write per-route index.html files with unique title/description/canonical/OG,
 * JSON-LD (Organization, SoftwareApplication, FAQPage), and complete crawlable semantic HTML
 * inside <div id="root"> so crawlers receive full page text without JS while React mounts cleanly.
 */
import fs from "fs";
import path from "path";
import { COMPANY_LEGAL, LOGO, SITE, marketingSeoRoutes } from "./marketing-seo-routes.mjs";

function stripSlash(url) {
  return String(url || "").replace(/\/+$/, "");
}

function readOutDir() {
  const buildRoot = stripSlash(
    process.env.APPOINTZA_BUILD_OUT || "D:/aravindan/build/appointza",
  );
  return path.resolve(`${buildRoot}/wwwroot`);
}

function escapeHtml(value) {
  return String(value || "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function fullTitle(title) {
  if (!title) return "Appointza";
  return title.includes("Appointza") ? title : `${title} | Appointza`;
}

function buildJsonLd(route, canonical) {
  const blocks = [];

  if (route.path === "/") {
    blocks.push({
      "@context": "https://schema.org",
      "@type": "Organization",
      name: "Appointza",
      legalName: "APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED",
      url: `${SITE}/`,
      logo: LOGO,
      address: {
        "@type": "PostalAddress",
        addressLocality: "Chennai",
        addressRegion: "Tamil Nadu",
        addressCountry: "IN",
      },
    });
    blocks.push({
      "@context": "https://schema.org",
      "@type": "SoftwareApplication",
      name: "Appointza",
      applicationCategory: "BusinessApplication",
      operatingSystem: "Web, Android, iOS",
      url: `${SITE}/`,
      description: route.description,
      offers: {
        "@type": "Offer",
        price: "0",
        priceCurrency: "INR",
        description: "50 free booking credits on signup; 1 credit per booking with wallet recharge packs.",
      },
    });
  }

  if (Array.isArray(route.faqs) && route.faqs.length > 0) {
    blocks.push({
      "@context": "https://schema.org",
      "@type": "FAQPage",
      mainEntity: route.faqs.map((f) => ({
        "@type": "Question",
        name: f.q,
        acceptedAnswer: {
          "@type": "Answer",
          text: f.a,
        },
      })),
    });
  }

  if (blocks.length === 0) return "";
  return blocks
    .map(
      (b) =>
        `    <script type="application/ld+json">${JSON.stringify(b).replace(/<\/script/gi, "<\\/script")}</script>`,
    )
    .join("\n");
}

function buildStaticBodyHtml(route) {
  if (route.noindex || !route.h1) {
    return "";
  }

  const navLinks = [
    ["/", "Home"],
    ["/features", "Features"],
    ["/plans", "Plans & Pricing"],
    ["/use-cases", "Use Cases"],
    ["/demo", "Book a Demo"],
    ["/explore", "Explore"],
    ["/help", "Help Center"],
    ["/contact", "Contact"],
  ]
    .map(([href, label]) => `<a href="${href}" style="margin-right:16px;color:#0f172a;text-decoration:none">${label}</a>`)
    .join("");

  const sectionsHtml = (route.sections || [])
    .map((sec) => {
      const paras = (sec.paragraphs || [])
        .map((p) => `<p style="margin:0 0 12px;color:#334155;line-height:1.65">${escapeHtml(p)}</p>`)
        .join("");
      const list = sec.items?.length
        ? `<ul style="margin:0 0 16px;padding-left:20px;color:#334155;line-height:1.65">${sec.items
            .map((it) => `<li style="margin-bottom:8px">${escapeHtml(it)}</li>`)
            .join("")}</ul>`
        : "";
      return `<section style="margin-top:28px"><h2 style="font-size:1.35rem;font-weight:700;color:#0f172a;margin:0 0 12px">${escapeHtml(sec.heading)}</h2>${paras}${list}</section>`;
    })
    .join("");

  const faqsHtml =
    Array.isArray(route.faqs) && route.faqs.length > 0
      ? `<section style="margin-top:32px"><h2 style="font-size:1.35rem;font-weight:700;color:#0f172a;margin:0 0 12px">Frequently Asked Questions</h2>${route.faqs
          .map(
            (f) =>
              `<div style="margin-bottom:16px"><h3 style="font-size:1.05rem;font-weight:600;color:#0f172a;margin:0 0 4px">${escapeHtml(f.q)}</h3><p style="margin:0;color:#334155;line-height:1.6">${escapeHtml(f.a)}</p></div>`,
          )
          .join("")}</section>`
      : "";

  return [
    `<div data-prerender="appointza" style="font-family:Inter,system-ui,sans-serif;max-width:960px;margin:0 auto;padding:24px 16px 48px;color:#0f172a">`,
    `<header style="padding-bottom:16px;border-bottom:1px solid #e2e8f0;margin-bottom:28px"><a href="/" style="font-weight:700;font-size:1.25rem;color:#0f172a;text-decoration:none;margin-right:24px">Appointza</a><nav aria-label="Primary" style="display:inline">${navLinks}</nav></header>`,
    `<main>`,
    `<h1 style="font-size:2rem;font-weight:800;line-height:1.2;margin:0 0 16px">${escapeHtml(route.h1)}</h1>`,
    route.intro
      ? `<p style="font-size:1.1rem;line-height:1.65;color:#334155;margin:0 0 24px">${escapeHtml(route.intro)}</p>`
      : "",
    `<p style="margin:0 0 24px"><a href="/register" style="display:inline-block;padding:10px 20px;background:#0f172a;color:#fff;border-radius:8px;text-decoration:none;font-weight:600;margin-right:12px">Start Free (50 Free Credits)</a><a href="/demo" style="display:inline-block;padding:10px 20px;border:1px solid #cbd5e1;color:#0f172a;border-radius:8px;text-decoration:none;font-weight:600">Book a Demo</a></p>`,
    sectionsHtml,
    faqsHtml,
    `</main>`,
    `<footer style="margin-top:40px;padding-top:20px;border-top:1px solid #e2e8f0;font-size:0.875rem;color:#475569"><p style="margin:0 0 8px">${escapeHtml(COMPANY_LEGAL)}</p><p style="margin:0"><a href="/privacy" style="color:#475569;margin-right:16px">Privacy Policy</a><a href="/terms" style="color:#475569;margin-right:16px">Terms of Service</a><a href="/contact" style="color:#475569">Contact</a></p></footer>`,
    `</div>`,
  ].join("");
}

function applyMeta(shellHtml, route) {
  const title = fullTitle(route.title);
  const description = route.description || "";
  const canonical = route.canonical || `${SITE}${route.path === "/" ? "/" : route.path}`;
  const robots = route.noindex
    ? "noindex, nofollow"
    : "index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1";

  let html = shellHtml;

  html = html.replace(/<title>[\s\S]*?<\/title>/i, `<title>${escapeHtml(title)}</title>`);

  html = html.replace(
    /<meta\s+name="description"\s+content="[^"]*"\s*\/?>/i,
    `<meta name="description" content="${escapeHtml(description)}" />`,
  );

  html = html.replace(
    /<meta\s+name="robots"\s+content="[^"]*"\s*\/?>/i,
    `<meta name="robots" content="${escapeHtml(robots)}" />`,
  );

  if (/<link\s+rel="canonical"/i.test(html)) {
    html = html.replace(
      /<link\s+rel="canonical"\s+href="[^"]*"\s*\/?>/i,
      `<link rel="canonical" href="${escapeHtml(canonical)}" />`,
    );
  } else {
    html = html.replace(
      /<meta\s+name="description"[^>]*>/i,
      (m) => `${m}\n    <link rel="canonical" href="${escapeHtml(canonical)}" />`,
    );
  }

  const ogPairs = [
    ["og:type", "website"],
    ["og:url", canonical],
    ["og:title", title],
    ["og:description", description],
    ["og:image", LOGO],
    ["twitter:card", "summary_large_image"],
    ["twitter:url", canonical],
    ["twitter:title", title],
    ["twitter:description", description],
    ["twitter:image", LOGO],
  ];

  for (const [prop, content] of ogPairs) {
    const isTwitter = prop.startsWith("twitter:");
    const attr = isTwitter ? "name" : "property";
    const pattern = new RegExp(
      `<meta\\s+${attr}="${prop.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}"\\s+content="[^"]*"\\s*/?>`,
      "i",
    );
    const tag = `<meta ${attr}="${prop}" content="${escapeHtml(content)}" />`;
    if (pattern.test(html)) {
      html = html.replace(pattern, tag);
    }
  }

  const jsonLd = buildJsonLd(route, canonical);
  if (jsonLd) {
    html = html.replace(/<\/head>/i, `${jsonLd}\n  </head>`);
  }

  const bodyHtml = buildStaticBodyHtml(route);
  if (bodyHtml) {
    html = html.replace(
      /<div\s+id="root">[^<]*(?:<!--[\s\S]*?-->)?[^<]*<\/div>/i,
      `<div id="root">${bodyHtml}</div>`,
    );
  }

  return html;
}

function writeRouteShell(outDir, route, shellHtml) {
  const html = applyMeta(shellHtml, route);
  const normalized = route.path === "/" ? "/" : route.path.replace(/\/+$/, "");
  const relativePath =
    normalized === "/" ? "index.html" : `${normalized.slice(1)}/index.html`;
  const target = path.join(outDir, relativePath);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, html, "utf8");
}

function main() {
  const outDir = readOutDir();
  const rootIndex = path.join(outDir, "index.html");
  if (!fs.existsSync(rootIndex)) {
    console.warn(`[prerender] Skip — no index.html at ${rootIndex}`);
    process.exit(0);
  }

  const shellHtml = fs.readFileSync(rootIndex, "utf8");
  const written = new Set();

  for (const route of marketingSeoRoutes) {
    if (written.has(route.path)) continue;
    written.add(route.path);
    writeRouteShell(outDir, route, shellHtml);
  }

  const manifestPath = path.join(outDir, "marketing-prerender-routes.json");
  fs.writeFileSync(
    manifestPath,
    JSON.stringify(
      marketingSeoRoutes.map((r) => ({
        path: r.path,
        canonical: r.canonical || `${SITE}${r.path}`,
      })),
      null,
      2,
    ),
    "utf8",
  );

  console.log(
    `[prerender] Wrote ${written.size} marketing HTML shells with crawlable content → ${outDir}`,
  );
}

main();
