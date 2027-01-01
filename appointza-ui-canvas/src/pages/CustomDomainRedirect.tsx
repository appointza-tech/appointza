import { lazy, Suspense, useCallback, useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { Loader2, AlertCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { environment } from "@/utils/environment";
import { extractOrganisationCustomSubdomain, isOrgLocTempId } from "@/utils/orgPublicSiteUrl.util";
import {
  readPublicSiteSubdomainResolve,
  shouldForcePublicSiteRefresh,
  writePublicSiteSubdomainResolve,
} from "@/utils/publicSiteCache.util";

const Index = lazy(() => import("./Index"));
const OrganisationSiteTemplateView = lazy(() =>
  import("@/components/template/OrganisationSiteTemplateView").then((m) => ({
    default: m.OrganisationSiteTemplateView,
  })),
);

const RESOLVE_TIMEOUT_MS = 12_000;

const PublicSiteSkeleton = ({ subdomain }: { subdomain: string }) => (
  <div className="min-h-screen bg-gradient-to-b from-slate-50 to-slate-100">
    <div className="mx-auto max-w-3xl px-4 py-10">
      <div className="mb-8 h-10 w-48 animate-pulse rounded-md bg-slate-200" />
      <div className="mb-4 h-6 w-72 animate-pulse rounded-md bg-slate-200" />
      <div className="mb-10 h-4 w-full max-w-md animate-pulse rounded-md bg-slate-200" />
      <div className="grid gap-4 sm:grid-cols-2">
        <div className="h-40 animate-pulse rounded-xl bg-white shadow-sm" />
        <div className="h-40 animate-pulse rounded-xl bg-white shadow-sm" />
      </div>
      <p className="mt-8 text-center text-sm text-slate-500">
        Loading booking page for {subdomain || "this business"}…
      </p>
    </div>
  </div>
);

type SubdomainResolveResult = {
  organisationlocationid?: number;
  orgloctempid?: string;
  organisationname?: string;
};

const CustomDomainRedirect = () => {
  const navigate = useNavigate();
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState("");
  const [locationId, setLocationId] = useState(0);
  const [retryToken, setRetryToken] = useState(0);
  const subdomain = extractOrganisationCustomSubdomain(window.location.host) || "";

  const resolveSubdomain = useCallback(async () => {
    let redirecting = false;
    let cachedResolve: ReturnType<typeof readPublicSiteSubdomainResolve> = null;
    try {
      setIsLoading(true);
      setError("");

      if (!subdomain) {
        setError("main-page");
        return;
      }

      cachedResolve = !shouldForcePublicSiteRefresh()
        ? readPublicSiteSubdomainResolve(subdomain)
        : null;

      const postJson = async (path: string, body: unknown) => {
        const options: RequestInit = {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(body),
          signal: AbortSignal.timeout(RESOLVE_TIMEOUT_MS),
        };

        const apiBase = (environment.baseurl || "").replace(/\/+$/, "");
        // Prefer configured API origin first (subdomain same-origin often has no /api proxy).
        if (apiBase) {
          const response = await fetch(`${apiBase}${path}`, options);
          if (!response.ok) {
            throw new Error(
              `Failed to call ${path}: ${response.statusText || response.status}`,
            );
          }
          return response.json();
        }

        const sameOriginResponse = await fetch(path, options);
        if (!sameOriginResponse.ok) {
          throw new Error(
            `Failed to call ${path}: ${sameOriginResponse.statusText || sameOriginResponse.status}`,
          );
        }
        return sameOriginResponse.json();
      };

      const payload = await postJson("/api/OrganisationSite/ResolveTemplateBySubdomain", {
        item: { customUrl: subdomain },
      });
      const resolved = (payload?.item || payload) as SubdomainResolveResult | null;

      writePublicSiteSubdomainResolve(subdomain, {
        orgLocTempId: resolved?.orgloctempid,
        organisationlocationid: resolved?.organisationlocationid,
      });

      const orgName = (resolved?.organisationname || "").trim();
      if (orgName) {
        document.title = orgName;
      }

      const orgLocTempId = (resolved?.orgloctempid || "").trim();
      if (orgLocTempId && isOrgLocTempId(orgLocTempId)) {
        redirecting = true;
        navigate(`/template/${encodeURIComponent(orgLocTempId)}`, { replace: true });
        return;
      }

      const resolvedLocationId = resolved?.organisationlocationid || 0;
      if (!resolvedLocationId) {
        throw new Error("No location found for this subdomain. Check organisationlocation.customurl.");
      }

      setLocationId(resolvedLocationId);
    } catch (resolveError) {
      if (cachedResolve?.orgLocTempId && isOrgLocTempId(cachedResolve.orgLocTempId)) {
        redirecting = true;
        navigate(`/template/${encodeURIComponent(cachedResolve.orgLocTempId)}`, { replace: true });
        return;
      }
      if (cachedResolve?.organisationlocationid) {
        setLocationId(cachedResolve.organisationlocationid);
        return;
      }
      console.error("Error processing custom domain:", resolveError);
      setError(
        resolveError instanceof Error ? resolveError.message : "Unknown error occurred",
      );
    } finally {
      if (!redirecting) {
        setIsLoading(false);
      }
    }
  }, [navigate, subdomain]);

  useEffect(() => {
    void resolveSubdomain();
  }, [resolveSubdomain, retryToken]);

  if (isLoading) {
    return <PublicSiteSkeleton subdomain={subdomain} />;
  }

  if (locationId > 0) {
    return (
      <Suspense fallback={<PublicSiteSkeleton subdomain={subdomain} />}>
        <OrganisationSiteTemplateView locationId={locationId} />
      </Suspense>
    );
  }

  if (error === "main-page") {
    return (
      <Suspense
        fallback={
          <div className="flex min-h-screen items-center justify-center">
            <Loader2 className="h-8 w-8 animate-spin text-blue-600" />
          </div>
        }
      >
        <Index />
      </Suspense>
    );
  }

  if (error) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-[#f5f7f9] px-4">
        <div className="mx-auto max-w-md rounded-xl border border-slate-200 bg-white p-6 text-center shadow-sm">
          <AlertCircle className="mx-auto mb-3 h-10 w-10 text-slate-500" />
          <h1 className="mb-1.5 text-xl font-semibold text-slate-900">Business site not found</h1>
          <p className="mb-5 text-sm text-slate-600">
            This business website does not exist or is no longer active.
          </p>
          <div className="flex flex-wrap items-center justify-center gap-3">
            <Button type="button" variant="outline" onClick={() => setRetryToken((n) => n + 1)}>
              Retry
            </Button>
            <Button asChild>
              <a href="https://appointza.com/">Go to Appointza</a>
            </Button>
          </div>
        </div>
      </div>
    );
  }

  return null;
};

export default CustomDomainRedirect;
