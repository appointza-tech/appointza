import path from "path";
import { fileURLToPath } from "url";
import react from "@vitejs/plugin-react-swc";

const dir = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(dir, "..");
const mocked = /(?:contexts\/AuthContext|hooks\/useOnboardingStatus|hooks\/useOrganisationCatalogOfferings|services\/assistant\.service|services\/supportTicket\.service|OrganizationSidebarLocation|OrganizationTopBar|DashboardSwitcher|components\/Seo|OrgTemplateAssetsProvider)(?:\.[jt]sx?)?$/;

export default {
  root,
  configFile: false,
  publicDir: false,
  cacheDir: path.join(dir, ".vite"),
  plugins: [
    {
      name: "mock-assistant-services",
      enforce: "pre",
      resolveId(source) {
        if (mocked.test(source.replace(/\\/g, "/"))) return path.join(dir, "mock.tsx");
      },
    },
    react(),
    {
      name: "test-routes",
      configureServer(server) {
        server.middlewares.use((req, _res, next) => {
          if (req.url && req.url.startsWith("/organization")) {
            const q = req.url.includes("?") ? req.url.slice(req.url.indexOf("?")) : "";
            req.url = "/__assistant_test/index.html" + q;
          }
          next();
        });
      },
    },
  ],
  resolve: { alias: { "@": path.join(root, "src") } },
  server: { host: "localhost", port: 8099, strictPort: true },
};
