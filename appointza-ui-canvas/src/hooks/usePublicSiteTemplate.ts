import { useEffect, useMemo, useState } from "react";
import {
  isPublicSiteCacheStale,
  readPublicSiteCache,
  readFreshPublicSiteCache,
  writePublicSiteCache,
} from "@/utils/publicSiteCache.util";
import { nextHtmlIfChanged, preparePublicSiteIframeHtml } from "@/utils/publicTemplateHtml.util";
import { getPublicHtmlByLocationId } from "@/services/publicHtml.service";

type UsePublicSiteTemplateResult = {
  renderedHtml: string;
  loading: boolean;
  fromCache: boolean;
};

function errorPageHtml(title: string, message: string): string {
  return `<!DOCTYPE html>
<html>
<head>
    <title>${title}</title>
    <style>
        body { font-family: Arial, sans-serif; margin: 40px; text-align: center; }
        .error { color: #dc2626; font-size: 1.2rem; }
    </style>
</head>
<body>
    <div class="error">
        <h1>${title}</h1>
        <p>${message}</p>
    </div>
</body>
</html>`;
}

/** Single server API: resolve + bind template + return HTML. */
async function fetchPublicHtmlByLocation(
  locationId: number,
  versionKey?: string,
): Promise<{
  renderedHtml: string;
  versionKey: string;
  organisationId: number;
  notModified?: boolean;
}> {
  const result = await getPublicHtmlByLocationId(locationId, { versionKey });
  if (result.notModified) {
    return {
      renderedHtml: "",
      versionKey: versionKey || `loc:${locationId}`,
      organisationId: 0,
      notModified: true,
    };
  }
  return {
    renderedHtml:
      result?.html ||
      errorPageHtml("Site Details Not Found", "No site details were returned for this location."),
    versionKey: result?.versionKey || `loc:${locationId}`,
    organisationId: result?.organisationid ?? 0,
  };
}

export function usePublicSiteTemplate(locationId: number): UsePublicSiteTemplateResult {
  const cachedEntry = locationId > 0 ? readPublicSiteCache(locationId) : null;
  const cacheValid = !!cachedEntry && !isPublicSiteCacheStale(locationId);

  const [renderedHtml, setRenderedHtml] = useState(() => cachedEntry?.renderedHtml ?? "");
  const [organisationId, setOrganisationId] = useState(() => cachedEntry?.organisationId ?? 0);
  const [loading, setLoading] = useState(() => !cacheValid);
  const [fromCache, setFromCache] = useState(cacheValid);

  const iframeHtml = useMemo(
    () => preparePublicSiteIframeHtml(renderedHtml, organisationId),
    [renderedHtml, organisationId],
  );

  useEffect(() => {
    if (locationId <= 0) {
      setRenderedHtml(
        errorPageHtml("Invalid or Expired Link", "This booking link is invalid or has expired."),
      );
      setLoading(false);
      setFromCache(false);
      return;
    }

    const cached = readPublicSiteCache(locationId);
    const freshCache = readFreshPublicSiteCache(locationId);
    const canUseCache = !!freshCache;

    if (canUseCache || cached?.renderedHtml) {
      setRenderedHtml((prev) => nextHtmlIfChanged(prev, (freshCache ?? cached)!.renderedHtml));
      setLoading(false);
      setFromCache(true);
    } else {
      setLoading(true);
      setFromCache(false);
    }

    // Always revalidate in the background via If-None-Match ETag (stale-while-revalidate)
    // so subdomain origins never serve stale cached HTML after updates on appointza.com.

    let cancelled = false;

    const load = async () => {
      try {
        const result = await fetchPublicHtmlByLocation(locationId, cached?.versionKey);
        if (cancelled) return;

        if (result.notModified && cached?.renderedHtml) {
          const resolvedOrgId = cached.organisationId || 0;
          if (resolvedOrgId > 0) {
            setOrganisationId(resolvedOrgId);
          }
          writePublicSiteCache(locationId, {
            organisationId: resolvedOrgId || undefined,
            versionKey: cached.versionKey,
            renderedHtml: cached.renderedHtml,
          });
          return;
        }

        const previousVersion = cached?.versionKey;
        const changed = previousVersion !== result.versionKey || !cached?.renderedHtml;
        const nextOrgId = result.organisationId || cached?.organisationId || 0;

        if (nextOrgId > 0) {
          setOrganisationId(nextOrgId);
        }

        if (changed || !cached?.renderedHtml) {
          setRenderedHtml((prev) => nextHtmlIfChanged(prev, result.renderedHtml));
          writePublicSiteCache(locationId, {
            organisationId: nextOrgId || undefined,
            versionKey: result.versionKey,
            renderedHtml: result.renderedHtml,
          });
          setFromCache(false);
        } else {
          writePublicSiteCache(locationId, {
            organisationId: nextOrgId || undefined,
            versionKey: result.versionKey,
            renderedHtml: cached.renderedHtml,
          });
        }
      } catch (error) {
        if (cancelled) return;
        if (!cached?.renderedHtml) {
          const message = error instanceof Error ? error.message : "Unknown error occurred";
          setRenderedHtml(errorPageHtml("Failed to Load Template", message));
        }
      } finally {
        if (!cancelled) {
          setLoading(false);
        }
      }
    };

    void load();

    return () => {
      cancelled = true;
    };
  }, [locationId]);

  return { renderedHtml: iframeHtml, loading, fromCache };
}
