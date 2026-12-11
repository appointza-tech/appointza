/**
 * Post-Vite build: write per-route index.html shells with unique title/description/canonical/OG.
 * BUG-60 / BUG-62
 */
import fs from "fs";
import path from "path";
import { fileURLToPath } from "url";
import { LOGO, SITE, marketingSeoRoutes } from "./marketing-seo-routes.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));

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
    `[prerender] Wrote ${written.size} marketing HTML shells → ${outDir}`,
  );
}

main();