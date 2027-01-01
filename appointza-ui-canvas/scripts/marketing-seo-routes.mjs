/**
 * Build-time marketing route SEO & crawlable prerender content.
 * Every fact here reflects live Appointza product capabilities in this codebase.
 */

const SITE = "https://appointza.com";
const LOGO = `${SITE}/images/appointza-logo.png`;
const COMPANY_LEGAL = "APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED, Chennai, Tamil Nadu, India";

const HOME_SEO_TITLE =
  "Appointza — Free Custom Business Website, Online Booking & Instant UPI/Razorpay Software";
const HOME_SEO_DESCRIPTION =
  "Launch a free custom website for your organisation with direct online bookings for appointments, room stays, and events, instant UPI & Razorpay payments, and 50 free booking credits. Built in Chennai by APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED.";

const SHARED_FAQS = [
  {
    q: "How does Appointza pricing and the credit wallet work?",
    a: "Every new organisation starts with 50 free booking credits in its Appointza credit wallet—no credit card required. Each booking uses 1 credit, and you can top up with recharge packs whenever you need more. There is zero marketplace commission on direct bookings.",
  },
  {
    q: "Does every business get a custom website?",
    a: "Yes. Appointza gives every organisation a free branded public website (yourbusiness.appointza.com) with selectable templates, your logo, photos, services, room rates, events, business hours, map location, and direct booking buttons.",
  },
  {
    q: "How do online payments and instant UPI work?",
    a: "Connect your own Razorpay credentials in Payment Settings to accept instant UPI, cards, and netbanking directly from customers during appointment and event booking. Stays can also be booked with pay-at-property.",
  },
  {
    q: "Which industries can use Appointza?",
    a: "Appointza is built for Indian service and hospitality businesses, including homestays and resorts in Tamil Nadu, salons and spas, clinics and doctors, turfs and sports venues, and event organisers.",
  },
  {
    q: "Who builds and operates Appointza?",
    a: "Appointza is developed and operated by APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED, based in Chennai, Tamil Nadu, India.",
  },
];

/**
 * @typedef {{
 *   path: string;
 *   title: string;
 *   description: string;
 *   canonical?: string;
 *   noindex?: boolean;
 *   h1?: string;
 *   intro?: string;
 *   sections?: { heading: string; paragraphs?: string[]; items?: string[] }[];
 *   faqs?: { q: string; a: string }[];
 * }} MarketingSeoRoute
 */

/** @type {MarketingSeoRoute[]} */
export const marketingSeoRoutes = [
  {
    path: "/",
    title: HOME_SEO_TITLE,
    description: HOME_SEO_DESCRIPTION,
    canonical: `${SITE}/`,
    h1: "Free Custom Website & Online Booking Software for Indian Businesses",
    intro:
      "Appointza gives every service and hospitality organisation its own branded public website and commission-free online booking engine. Accept service appointments, room stays, and event registrations with instant UPI and Razorpay payments.",
    sections: [
      {
        heading: "Everything Your Business Needs to Take Direct Bookings",
        items: [
          "Free custom website for every organisation (yourbusiness.appointza.com) with customizable templates, gallery assets, business hours, and location map.",
          "Service appointment scheduling with configurable time slots, concurrent capacity, weekday/weekend and offer pricing, and holiday/leave controls.",
          "Hospitality and stay booking engine for homestays, resorts, and serviced apartments with room inventory, weekday and weekend room rates, packages, food menu, nearby places, and check-in/check-out policies.",
          "Event registration and ticketing with attendee counts, slot limits, and check-in management.",
          "Instant UPI and online payments via your own Razorpay account, plus pay-at-property for room stays.",
          "Operations console with bookings calendar, staff logins, customer directory, reports, loyalty points, and credit wallet management.",
        ],
      },
      {
        heading: "Industries Served Across India",
        items: [
          "Homestays, resorts, cottages, and serviced apartments in Tamil Nadu (Kodaikanal, Ooty, Yercaud, Yelagiri, ECR, Pondicherry, and beyond) taking direct commission-free room bookings.",
          "Salons, spas, grooming studios, and wellness centres managing multi-service appointments and repeat customers.",
          "Clinics, dental practices, physiotherapy centres, and consultants running structured slot schedules.",
          "Turfs, box cricket, badminton courts, and sports venues managing hourly slot bookings.",
          "Event organisers, workshops, and community hosts managing registrations and paid entry.",
        ],
      },
      {
        heading: "How Appointza Works",
        items: [
          "1. Sign up free and set up your organisation profile, business hours, and catalogue (services, rooms, or events).",
          "2. Publish your free custom website at yourbusiness.appointza.com using ready-made templates and your own photos.",
          "3. Share your website link on Google, Instagram, or WhatsApp and accept direct bookings with instant UPI/Razorpay payments.",
        ],
      },
      {
        heading: "Simple Credit Wallet Pricing — Zero Commission",
        paragraphs: [
          "Every new organisation starts with 50 free booking credits in its Appointza credit wallet—no credit card required. Each booking uses 1 credit. When you need more capacity, top up with transparent recharge packs while keeping 100% of your direct booking revenue.",
        ],
      },
    ],
    faqs: SHARED_FAQS,
  },
  {
    path: "/features",
    title: "Appointza Features — Custom Business Website, Booking Engine & Instant UPI Payments",
    description:
      "Explore Appointza features: free custom website per organisation, slot-based appointments, homestay & resort room booking, event ticketing, instant UPI/Razorpay payments, staff access, reports, and loyalty.",
    canonical: `${SITE}/features`,
    h1: "Powerful Features for Service & Hospitality Businesses",
    intro:
      "Appointza combines a free branded public website with a complete booking and operations console so you can accept direct bookings without paying marketplace commissions.",
    sections: [
      {
        heading: "Core Platform Capabilities",
        items: [
          "Custom Organisation Website: Get a live branded site at yourbusiness.appointza.com with responsive templates, photo assets, service menus, room listings, and instant booking links.",
          "Appointment Slot Engine: Set business hours, service durations, concurrent slot capacity, booking windows, holidays, and weekday/weekend pricing.",
          "Hospitality & Room Stays: Manage rooms, occupancy, weekday and weekend night rates, stay packages, food menus, nearby attractions, and cancellation policies.",
          "Event Registrations: Publish public or private events with entry pricing, attendee count support, slot limits, and check-in tracking.",
          "Instant UPI & Razorpay Payments: Connect your own Razorpay account for online appointment and event payments, with verified payment capture.",
          "Customer Portal & Loyalty: Customers can view, reschedule, or cancel bookings, leave reviews, and earn loyalty points on completed visits.",
          "Operations Console: Manage bookings, customers, multi-location settings, staff accounts, reports, and your 50-free-credit wallet from one dashboard.",
        ],
      },
    ],
    faqs: SHARED_FAQS.slice(0, 3),
  },
  {
    path: "/plans",
    title: "Appointza Plans & Pricing — 50 Free Booking Credits, 1 Credit Per Booking, Zero Commission",
    description:
      "Transparent Appointza pricing: start with 50 free booking credits and a free custom website. Pay 1 credit per booking with easy wallet recharge packs and zero commission on direct UPI/Razorpay bookings.",
    canonical: `${SITE}/plans`,
    h1: "Simple Credit Wallet Pricing — Start with 50 Free Credits",
    intro:
      "Every organisation on Appointza gets the full platform, a free custom website, and 50 free booking credits at signup. Each booking uses 1 credit—no hidden commissions and no credit card required to start.",
    sections: [
      {
        heading: "What Is Included for Every Organisation",
        items: [
          "50 free booking credits in your Appointza credit wallet when you register.",
          "1 credit per booking—recharge your wallet anytime as your bookings grow.",
          "Free branded custom website (yourbusiness.appointza.com) with customizable templates.",
          "Zero commission on direct appointments, room stays, and event registrations.",
          "Direct online payments with instant UPI, cards, and netbanking through your own Razorpay account.",
          "Full operations console: bookings calendar, staff logins, customer directory, reports, and loyalty.",
        ],
      },
    ],
    faqs: SHARED_FAQS,
  },
  {
    path: "/demo",
    title: "Book a Live Appointza Demo — See Custom Websites & Direct Bookings in Action",
    description:
      "Schedule a free walkthrough of Appointza for your homestay, resort, salon, clinic, turf, or event business. See how your free custom website, booking engine, and instant UPI payments work.",
    canonical: `${SITE}/demo`,
    h1: "Book a Personalized Appointza Demo",
    intro:
      "See how Appointza sets up your free custom business website, direct online booking engine, credit wallet (50 free credits), and instant UPI/Razorpay payments tailored to your industry.",
    sections: [
      {
        heading: "What We Cover in Your Demo",
        items: [
          "Setting up your organisation profile, locations, business hours, and services, rooms, or events.",
          "Publishing your custom website at yourbusiness.appointza.com in minutes.",
          "Taking direct bookings for homestays/resorts in Tamil Nadu, salons, clinics, turfs, or events.",
          "Connecting your Razorpay account for instant UPI and online payment collection.",
          "Using the credit wallet (50 free credits, 1 credit per booking), customer directory, and reports.",
        ],
      },
    ],
    faqs: SHARED_FAQS.slice(0, 3),
  },
  {
    path: "/use-cases",
    title: "Appointza Use Cases — Homestays in Tamil Nadu, Salons, Clinics, Turfs & Events",
    description:
      "See how homestays and resorts in Tamil Nadu, salons, clinics, sports turfs, and event organisers use Appointza for commission-free direct bookings and custom websites.",
    canonical: `${SITE}/use-cases`,
    h1: "Built for Service & Hospitality Businesses Across India",
    intro:
      "From hill-station homestays in Tamil Nadu to neighbourhood salons, clinics, turfs, and event hosts, Appointza adapts to how your business schedules customers and collects payments.",
    sections: [
      {
        heading: "Industries Powered by Appointza",
        items: [
          "Homestays & Resorts in Tamil Nadu: Showcase rooms, weekday and weekend tariffs, food menus, packages, and nearby attractions on your own website and accept direct stay bookings without OTA commissions.",
          "Salons & Spas: Let clients pick multiple services, choose open slots, see offer pricing, and pay via instant UPI/Razorpay.",
          "Clinics & Healthcare Practices: Manage doctor schedules, slot limits, leave dates, and patient appointment history.",
          "Turfs & Sports Venues: Publish hourly slot availability with automatic conflict prevention and instant online booking.",
          "Event Organisers: Run paid or free event registrations with attendee counts, slot capacity enforcement, and check-in lists.",
        ],
      },
    ],
    faqs: SHARED_FAQS.slice(0, 3),
  },
  {
    path: "/explore",
    title: "Explore Businesses on Appointza — Book Appointments, Stays & Events",
    description:
      "Discover local businesses on Appointza and book service appointments, homestay and resort stays, and upcoming events directly.",
    canonical: `${SITE}/explore`,
    h1: "Explore Businesses, Services, Stays & Events",
    intro:
      "Browse organisations on Appointza and book appointments, homestay or resort rooms, and events directly with the business.",
    sections: [
      {
        heading: "Direct Booking Categories",
        items: [
          "Service appointments at salons, spas, clinics, and local professionals.",
          "Room stays at homestays, resorts, cottages, and serviced apartments.",
          "Upcoming local events, workshops, and community gatherings.",
        ],
      },
    ],
  },
  {
    path: "/explore-services",
    title: "Explore Businesses on Appointza — Book Appointments, Stays & Events",
    description:
      "Discover local businesses on Appointza and book service appointments, homestay and resort stays, and upcoming events directly.",
    canonical: `${SITE}/explore`,
    h1: "Explore Services & Businesses on Appointza",
    intro:
      "Browse verified organisations on Appointza and book directly online.",
  },
  {
    path: "/services",
    title: "Services — Book on Appointza",
    description:
      "Browse services from salons, clinics, gyms and businesses on Appointza.",
    canonical: `${SITE}/services`,
    h1: "Popular Services on Appointza",
    intro:
      "Browse services offered by salons, spas, clinics, gyms, turfs and other local businesses on Appointza, and book an appointment directly with the business.",
    sections: [
      {
        heading: "Find and Book a Service",
        items: [
          "Compare services by business, location and price before you book.",
          "Pick an available date and time slot on the business booking page.",
          "Pay online with UPI or Razorpay where the business accepts online payments, or pay at the business.",
        ],
      },
      {
        heading: "For Businesses",
        paragraphs: [
          "Every organisation on Appointza gets a free branded website with its services, prices, business hours and direct booking buttons. New organisations start with 50 free booking credits.",
        ],
      },
    ],
  },
  {
    path: "/events",
    title: "Events — Browse all public events | Appointza",
    description:
      "Browse all upcoming public events on Appointza and book tickets.",
    canonical: `${SITE}/events`,
    h1: "Upcoming Public Events on Appointza",
    intro:
      "Browse upcoming public events, workshops and classes listed by organisers on Appointza, and book your tickets online.",
    sections: [
      {
        heading: "Discover and Book Events",
        items: [
          "See upcoming events with dates, venues, entry fees and available spots.",
          "Book tickets for yourself or a group directly with the organiser.",
          "Pay online with UPI or Razorpay where the organiser accepts online payments.",
        ],
      },
    ],
  },
  {
    path: "/organisations",
    title: "Organisations on Appointza",
    description:
      "Discover verified businesses and book on Appointza.",
    canonical: `${SITE}/organisations`,
    h1: "Organisations on Appointza",
    intro:
      "Discover businesses on Appointza, including salons, clinics, homestays, resorts, turfs and event organisers, and book appointments, stays and events directly.",
    sections: [
      {
        heading: "Browse Businesses",
        items: [
          "Open a business to see its services, rooms, events, photos, hours and location.",
          "Book directly on the business website or booking page.",
          "Businesses can list themselves free with a branded website at yourbusiness.appointza.com.",
        ],
      },
    ],
  },
  {
    path: "/help",
    title: "Appointza Help Center — FAQs on Bookings, Credit Wallet, Custom Websites & UPI Payments",
    description:
      "Find answers on setting up your Appointza custom website, 50 free booking credits, Razorpay/UPI payments, room stays, appointments, and event management.",
    canonical: `${SITE}/help`,
    h1: "Appointza Help Center & Frequently Asked Questions",
    intro:
      "Everything you need to launch your custom website, configure business hours and pricing, connect Razorpay for instant UPI payments, and manage bookings.",
    faqs: SHARED_FAQS,
  },
  {
    path: "/contact",
    title: "Contact Appointza — Sales, Support & Onboarding in Chennai",
    description:
      "Reach APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED in Chennai for product support, business onboarding, and demo requests.",
    canonical: `${SITE}/contact`,
    h1: "Contact Appointza",
    intro:
      "Have a question about launching your custom business website, setting up online bookings, or connecting Razorpay UPI payments? Get in touch with our team in Chennai.",
    sections: [
      {
        heading: "Company Information",
        paragraphs: [
          "Appointza is operated by APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED, Chennai, Tamil Nadu, India. Reach out for onboarding assistance, product demos, or technical support.",
        ],
      },
    ],
  },
  {
    path: "/blog",
    title: "Appointza Blog — Direct Booking Guides for Homestays, Salons, Clinics & Venues",
    description:
      "Practical guides on direct bookings, custom business websites, instant UPI payments, and reducing no-shows for Indian service and hospitality businesses.",
    canonical: `${SITE}/blog`,
    h1: "Appointza Blog & Direct Booking Guides",
    intro:
      "Read practical guides on growing direct bookings, setting up your business website, and streamlining customer scheduling across India.",
  },
  {
    path: "/privacy",
    title: "Privacy Policy — Appointza",
    description:
      "How APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED collects, uses, and protects your data on Appointza.",
    canonical: `${SITE}/privacy`,
    h1: "Privacy Policy",
    intro:
      "This Privacy Policy explains how APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED (Chennai, Tamil Nadu, India) collects, uses, and safeguards information when businesses and customers use Appointza.",
  },
  {
    path: "/terms",
    title: "Terms of Service — Appointza",
    description:
      "Terms of Service governing use of the Appointza platform by organisations and customers.",
    canonical: `${SITE}/terms`,
    h1: "Terms of Service",
    intro:
      "These Terms of Service govern access to and use of Appointza, operated by APPOINTZA TECHNOLOGY (OPC) PRIVATE LIMITED, Chennai, Tamil Nadu, India.",
  },
  {
    path: "/delete-account",
    title: "Delete Account — Appointza",
    description:
      "Request deletion of your Appointza account and personal data. Email developer@appointza.com for account deletion requests.",
    canonical: `${SITE}/delete-account`,
    h1: "Delete your Appointza account",
    intro:
      "Use this page to request deletion of your Appointza account and associated personal data. You can also email developer@appointza.com with the subject Appointza account deletion.",
  },
  {
    path: "/login",
    title: "Log in — Appointza",
    description: "Sign in to your Appointza business or customer account.",
    canonical: `${SITE}/login`,
    noindex: true,
  },
  {
    path: "/register",
    title: "Sign up Free — Appointza (50 Free Booking Credits)",
    description:
      "Create your free Appointza business account with 50 free booking credits and a free custom website.",
    canonical: `${SITE}/register`,
    noindex: true,
  },
];

export { SITE, LOGO, COMPANY_LEGAL, SHARED_FAQS };
