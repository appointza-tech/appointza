/** Build-time marketing route SEO (BUG-60/62). Keep in sync with Seo/canonicals on public pages. */

const SITE = "https://appointza.com";
const LOGO = `${SITE}/images/appointza-logo.png`;

const HOME_SEO_TITLE =
  "Free Business Website & Online Booking Software | Appointza";
const HOME_SEO_DESCRIPTION =
  "Create a free business website with online appointment booking, payments, WhatsApp reminders, slot scheduling, and business management for salons, clinics, gyms, events, resorts, and more.";

/** @type {{ path: string; title: string; description: string; canonical?: string; noindex?: boolean }[]} */
export const marketingSeoRoutes = [
  {
    path: "/",
    title: HOME_SEO_TITLE,
    description: HOME_SEO_DESCRIPTION,
    canonical: `${SITE}/`,
  },
  {
    path: "/plans",
    title: "Plans & pricing",
    description:
      "Appointza pricing — free plan with monthly booking quota, clear paid tiers.",
    canonical: `${SITE}/plans`,
  },
  {
    path: "/features",
    title: "Features",
    description:
      "Appointza features for online booking, WhatsApp, payments, staff, and multi-location management.",
    canonical: `${SITE}/features`,
  },
  {
    path: "/use-cases",
    title: "Use cases",
    description:
      "How salons, clinics, resorts, events, and service businesses use Appointza booking software.",
    canonical: `${SITE}/use-cases`,
  },
  {
    path: "/explore",
    title: "Explore businesses",
    description:
      "Browse Appointza businesses — book appointments, events, and room stays near you.",
    canonical: `${SITE}/explore`,
  },
  {
    path: "/explore-services",
    title: "Explore businesses",
    description:
      "Browse Appointza businesses — book appointments, events, and room stays near you.",
    canonical: `${SITE}/explore`,
  },
  {
    path: "/help",
    title: "Help center",
    description:
      "Appointza help center — FAQs for booking, WhatsApp, payments, and organisation setup.",
    canonical: `${SITE}/help`,
  },
  {
    path: "/contact",
    title: "Contact",
    description: "Contact Appointza support — sales, demos, and product help.",
    canonical: `${SITE}/contact`,
  },
  {
    path: "/privacy",
    title: "Privacy policy",
    description: "Appointza privacy policy — how we handle your data.",
    canonical: `${SITE}/privacy`,
  },
  {
    path: "/terms",
    title: "Terms of service",
    description: "Appointza terms of service for businesses and customers.",
    canonical: `${SITE}/terms`,
  },
  {
    path: "/delete-account",
    title: "Delete Account",
    description:
      "Request deletion of your Appointza account and personal data. Email developer@appointza.com for account deletion requests.",
    canonical: `${SITE}/delete-account`,
  },
  {
    path: "/blog",
    title: "Blog",
    description:
      "Appointza blog — guides on online booking, WhatsApp reminders, and growing service businesses.",
    canonical: `${SITE}/blog`,
  },
  {
    path: "/demo",
    title: "Book a demo",
    description: "Schedule a personalized Appointza product demo.",
    canonical: `${SITE}/demo`,
  },
  {
    path: "/login",
    title: "Log in",
    description: "Sign in to your Appointza account.",
    canonical: `${SITE}/login`,
    noindex: true,
  },
  {
    path: "/register",
    title: "Sign up",
    description: "Create your free Appointza business account.",
    canonical: `${SITE}/register`,
    noindex: true,
  },
];

export { SITE, LOGO };