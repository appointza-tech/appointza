import { Helmet } from "react-helmet-async";

type SeoProps = {
  title: string;
  description?: string;
};

const DEFAULT_DESCRIPTION =
  "Appointza — online booking, appointments, room stays, and business management.";

/** Shared document title helper for authenticated app pages (pairs with public Helmet usage). */
export function Seo({ title, description = DEFAULT_DESCRIPTION }: SeoProps) {
  const fullTitle = title.includes("Appointza") ? title : `${title} | Appointza`;
  return (
    <Helmet>
      <title>{fullTitle}</title>
      <meta name="description" content={description} />
    </Helmet>
  );
}

export default Seo;
