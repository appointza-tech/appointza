import { Helmet } from "react-helmet-async";

type SeoProps = {
  title: string;
  description?: string;
  /** Absolute or site-relative canonical URL. */
  canonical?: string;
  /** When true, ask crawlers not to index (app shells, auth, soft 404s). */
  noindex?: boolean;
  /** Open Graph / Twitter image URL (absolute preferred). */
  image?: string;
  /** og:type — default website */
  ogType?: string;
};

const DEFAULT_DESCRIPTION =
  "Appointza — online booking, appointments, room stays, and business management.";

/** Shared document head helper for marketing + app pages. */
export function Seo({
  title,
  description = DEFAULT_DESCRIPTION,
  canonical,
  noindex = false,
  image,
  ogType = "website",
}: SeoProps) {
  const fullTitle = title.includes("Appointza") ? title : `${title} | Appointza`;
  return (
    <Helmet>
      <title>{fullTitle}</title>
      <meta name="description" content={description} />
      {noindex ? (
        <meta name="robots" content="noindex, nofollow" />
      ) : (
        <meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1" />
      )}
      {canonical ? <link rel="canonical" href={canonical} /> : null}
      <meta property="og:type" content={ogType} />
      <meta property="og:title" content={fullTitle} />
      <meta property="og:description" content={description} />
      {canonical ? <meta property="og:url" content={canonical} /> : null}
      {image ? <meta property="og:image" content={image} /> : null}
      <meta name="twitter:card" content={image ? "summary_large_image" : "summary"} />
      <meta name="twitter:title" content={fullTitle} />
      <meta name="twitter:description" content={description} />
      {image ? <meta name="twitter:image" content={image} /> : null}
    </Helmet>
  );
}

export default Seo;
