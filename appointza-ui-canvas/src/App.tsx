import { lazy, Suspense, useEffect, useLayoutEffect, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { BrowserRouter, Routes, Route, Navigate, Outlet, useLocation } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { AuthProvider, useAuth } from "./contexts/AuthContext";
import { SafeArea } from "./components/common/SafeArea";
import { AppErrorBoundary } from "./components/common/AppErrorBoundary";
import { getPageArea, syncAnalyticsRoute } from "@/lib/analytics";
import { syncClarityRoute } from "@/lib/clarity";
import { GOOGLE_WEB_CLIENT_ID } from "./config/google";
import { useSafeArea } from "./hooks/useSafeArea";
import { GoogleOAuthProvider } from '@react-oauth/google';
import { Capacitor } from '@capacitor/core';
import { isOrganisationSubdomainHost } from "@/utils/orgPublicSiteUrl.util";
import { mustUseMainAppForAuth, redirectToLogin } from "@/utils/authNavigation.util";
import { isPublicBookingPagePath } from "@/utils/publicBookingRoute.util";
import { crmFeatures } from "@/utils/crmFeatures.util";
import { SOCIAL_ACCOUNTS_ENABLED } from "@/utils/socialFeatures.util";
import { Toaster } from "@/components/ui/toaster";
import { Toaster as Sonner } from "@/components/ui/sonner";
// Super-admin shell stays mounted (Angular-style): eager layout/guard so only the right-side page chunks suspend.
import SuperAdminRoute from "./components/superadmin/SuperAdminRoute";
import SuperAdminLayout from "./components/superadmin/SuperAdminLayout";

const Index = lazy(() => import("./pages/Index"));
const FullAppChrome = lazy(() => import("@/components/layout/FullAppChrome"));
const OrganizationLayout = lazy(() => import("@/components/layout/OrganizationLayout"));
const UserLayout = lazy(() => import("@/components/layout/UserLayout"));
const OnboardingGuard = lazy(() =>
  import("./components/onboarding/OnboardingGuard").then((m) => ({ default: m.OnboardingGuard })),
);
const EnsureAuthOnMainHost = lazy(() =>
  import("@/components/auth/EnsureAuthOnMainHost").then((m) => ({ default: m.EnsureAuthOnMainHost })),
);

// Lazy: all other routes (auth, marketing secondary, public browse, user, org, heavy pages).
const Login = lazy(() => import("./pages/Login"));
const AdminLogin = lazy(() => import("./pages/admin/AdminLogin"));
const AdminDashboard = lazy(() => import("./pages/admin/AdminDashboard"));
const SuperAdminDashboard = lazy(() => import("./pages/superadmin/Dashboard"));
const SuperAdminOrganisations = lazy(() => import("./pages/superadmin/Organisations"));
const SuperAdminOrganisationDetail = lazy(() => import("./pages/superadmin/OrganisationDetail"));
const SuperAdminOrganisationEdit = lazy(() => import("./pages/superadmin/OrganisationEdit"));
const SuperAdminLocations = lazy(() => import("./pages/superadmin/Locations"));
const SuperAdminLocationDetail = lazy(() => import("./pages/superadmin/LocationDetail"));
const SuperAdminUsers = lazy(() => import("./pages/superadmin/Users"));
const SuperAdminSupportTickets = lazy(() => import("./pages/superadmin/SupportTickets"));
const SuperAdminReferenceData = lazy(() => import("./pages/superadmin/ReferenceData"));
const SuperAdminReports = lazy(() => import("./pages/superadmin/Reports"));
const SuperAdminReportBuilder = lazy(() => import("./pages/superadmin/ReportBuilder"));
const OrganizationReports = lazy(() => import("./pages/organization/Reports"));
const OrganizationReportRunner = lazy(() => import("./pages/organization/ReportRunner"));
const NotFound = lazy(() => import("./pages/NotFound"));
const Register = lazy(() => import("./pages/Register"));
const RegisterBusinessProfile = lazy(() => import("./pages/RegisterBusinessProfile"));
const RegisterBusinessLocation = lazy(() => import("./pages/RegisterBusinessLocation"));
const RegisterBusinessOfferings = lazy(() => import("./pages/RegisterBusinessOfferings"));
const RegisterBusinessCreateItems = lazy(() => import("./pages/RegisterBusinessCreateItems"));
const RegisterBusinessWebsite = lazy(() => import("./pages/RegisterBusinessWebsite"));
const RegisterBusinessDomain = lazy(() => import("./pages/RegisterBusinessDomain"));
const RegisterBusinessComplete = lazy(() => import("./pages/RegisterBusinessComplete"));
const OtpVerification = lazy(() => import("./pages/OtpVerification"));
const PricingPlans = lazy(() => import("./pages/PricingPlans"));
const DemoRequest = lazy(() => import("./pages/DemoRequest"));
const UseCases = lazy(() => import("./pages/UseCases"));
const Features = lazy(() => import("./pages/Features"));
const Contact = lazy(() => import("./pages/Contact"));
const HelpCenter = lazy(() => import("./pages/HelpCenter"));
const Blog = lazy(() => import("./pages/Blog"));
const Terms = lazy(() => import("./pages/Terms"));
const Privacy = lazy(() => import("./pages/Privacy"));
const DeleteAccount = lazy(() => import("./pages/DeleteAccount"));
const OrganizationDashboard = lazy(() => import("./pages/organization/Dashboard"));
const TimingScreen = lazy(() => import("./pages/organization/Timing"));
const OrganizationServices = lazy(() => import("./pages/organization/Services"));
const OrganizationOnboardingWizard = lazy(() => import("./pages/organization/OrganizationOnboardingWizard"));
const CustomDomainScreen = lazy(() => import("./pages/organization/CustomDomain"));
const OrganizationAppointments = lazy(() => import("./pages/organization/Appointments"));
const StaffManagement = lazy(() => import("./pages/organization/StaffManagement"));
const OrganizationTemplates = lazy(() => import("./pages/organization/Templates"));
const TemplateBuilder = lazy(() => import("./pages/organization/TemplateBuilder"));
const OrganizationProfile = lazy(() => import("./pages/organization/Profile"));
const PaymentSettings = lazy(() => import("./pages/organization/PaymentSettings"));
const ReferenceValuesPage = lazy(() => import("./pages/organization/ReferenceValues"));
const ClientManagement = lazy(() => import("./pages/organization/ClientManagement"));
const OnSpotRegistration = lazy(() => import("./pages/organization/OnSpotRegistration"));
const ClientBookAppointment = lazy(() => import("./pages/organization/ClientBookAppointment"));
const AppointmentRecordPage = lazy(() => import("./pages/organization/AppointmentRecord"));
const ExploreServices = lazy(() => import("./pages/ExploreServices"));
const PublicBrowseEventsPage = lazy(() => import("./pages/PublicBrowseEventsPage"));
const PublicBrowseServicesPage = lazy(() => import("./pages/PublicBrowseServicesPage"));
const PublicBrowseOrganisationsPage = lazy(() => import("./pages/PublicBrowseOrganisationsPage"));
const OrganizationTemplate = lazy(() => import("./pages/OrganizationTemplate"));
const OrganizationDetail = lazy(() => import("./pages/user/OrganizationDetail"));
const UserDashboard = lazy(() => import("./pages/user/Dashboard"));
const UserProfile = lazy(() => import("./pages/user/UserProfile"));
const UserSettings = lazy(() => import("./pages/user/Settings"));
const UserAppointments = lazy(() => import("./pages/user/Appointments"));
const UserEvents = lazy(() => import("./pages/user/UserEvents"));
const EventBookingPage = lazy(() => import("./pages/user/EventBookingPage"));
const MyEventBookings = lazy(() => import("./pages/user/MyEventBookings"));
const AppointmentBooking = lazy(() => import("./pages/user/AppointmentBooking"));
const RoomBookingPage = lazy(() => import("./pages/RoomBookingPage"));
const OrganizationAssets = lazy(() => import("./pages/organization/Assets"));
const OrganizationLeads = lazy(() => import("./pages/organization/Leads"));
const CrmLayout = lazy(() => import("./pages/organization/CrmLayout"));
const CrmUnifiedInbox = lazy(() => import("./pages/organization/crm/CrmUnifiedInbox"));
const CrmEmailCampaigns = lazy(() => import("./pages/organization/crm/CrmEmailCampaigns"));
const CrmWhatsAppTemplates = lazy(() => import("./pages/organization/crm/CrmWhatsAppTemplates"));
const WhatsAppIntegrationSettings = lazy(() => import("./pages/organization/WhatsAppIntegrationSettings"));
const EmailIntegrationSettings = lazy(() => import("./pages/organization/EmailIntegrationSettings"));
const CrmWhatsAppCampaigns = lazy(() => import("./pages/organization/crm/CrmWhatsAppCampaigns"));
const CrmWhatsAppCampaignReports = lazy(() => import("./pages/organization/crm/CrmWhatsAppCampaignReports"));
const CrmWhatsAppAutomations = lazy(() => import("./pages/organization/crm/CrmWhatsAppAutomations"));
const CrmCatalogue = lazy(() => import("./pages/organization/CrmCatalogue"));
const CrmBusinessDiscovery = lazy(() => import("./pages/organization/crm/CrmBusinessDiscovery"));
const HospitalityContentPage = lazy(() => import("./pages/organization/HospitalityContent"));
const OrganisationLegacyRedirect = lazy(() => import("./pages/organization/OrganisationLegacyRedirect"));
const RoomDefinitionsPage = lazy(() => import("./pages/organization/RoomDefinitions"));
const RoomStatusPage = lazy(() => import("./pages/organization/RoomStatus"));
const OrganizationPublicPage = lazy(() => import("./pages/OrganizationPublicPage"));
const DynamicTemplatePage = lazy(() => import("./pages/DynamicTemplatePage"));
const CustomDomainRedirect = lazy(() => import("./pages/CustomDomainRedirect"));
const TurfDirectoryPage = lazy(() => import("./pages/TurfDirectoryPage"));
const SocialLayout = lazy(() => import("./pages/organization/social/SocialLayout"));
const SocialAccounts = lazy(() => import("./pages/organization/social/SocialAccounts"));
const SocialComposer = lazy(() => import("./pages/organization/social/SocialComposer"));
const SocialCalendar = lazy(() => import("./pages/organization/social/SocialCalendar"));

/** Lightweight route-chunk fallback — matches existing auth/loader styling. */
const RouteChunkFallback = () => (
  <div className="flex min-h-screen items-center justify-center bg-appointza-cream">
    <Loader2 className="h-8 w-8 animate-spin text-[#E85D4C]" aria-label="Loading" />
  </div>
);

/** Content-only fallback so the sidebar/shell stay mounted (Angular router-outlet style). */
const OutletFallback = () => (
  <div className="flex min-h-[40vh] w-full items-center justify-center">
    <Loader2 className="h-8 w-8 animate-spin text-[#E85D4C]" aria-label="Loading" />
  </div>
);

// Sends unauthenticated users on org subdomains to main-app `/login`.
const MainAppLoginRedirect = ({ returnPath }: { returnPath: string }) => {
  useEffect(() => {
    redirectToLogin(returnPath);
  }, [returnPath]);

  return (
    <div className="flex min-h-screen items-center justify-center bg-appointza-cream">
      <Loader2 className="h-8 w-8 animate-spin text-[#E85D4C]" aria-label="Redirecting to login" />
    </div>
  );
};

// Protected Route component - defined inside the app so it can be used after AuthProvider exists
const ProtectedRouteWrapper = ({ children, redirectTo }: { children: React.ReactNode; redirectTo: string }) => {
  const { isAuthenticated, authReady } = useAuth();
  const location = useLocation();
  const returnPath = `${location.pathname}${location.search}`;

  if (!authReady) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-appointza-cream">
        <Loader2 className="h-8 w-8 animate-spin text-[#E85D4C]" aria-label="Loading" />
      </div>
    );
  }

  if (!isAuthenticated) {
    console.log('Not authenticated, redirecting to login from:', returnPath);
    if (mustUseMainAppForAuth()) {
      return <MainAppLoginRedirect returnPath={returnPath} />;
    }
    return <Navigate to={redirectTo} replace state={{ from: returnPath }} />;
  }

  return <>{children}</>;
};

// Organization Route wrapper that includes onboarding guard
const OrganizationRouteWrapper = ({ children }: { children: React.ReactNode }) => {
  return (
    <Suspense fallback={<OutletFallback />}>
      <OnboardingGuard>{children}</OnboardingGuard>
    </Suspense>
  );
};

// Layout shells stay mounted after first load; page chunks swap inside Outlet only.
// Outer Suspense uses content fallback (not full-screen) so a brief layout load
// does not flash a blank page over the rest of the app chrome.
const OrganizationOutletLayout = () => (
  <Suspense fallback={<OutletFallback />}>
    <OrganizationLayout>
      <Suspense fallback={<OutletFallback />}>
        <Outlet />
      </Suspense>
    </OrganizationLayout>
  </Suspense>
);

/** Web: org chrome + Setup sidebar. Native app: standalone form screens. */
const RegisterOnboardingOutletLayout = () => {
  if (Capacitor.isNativePlatform()) {
    return (
      <Suspense fallback={<OutletFallback />}>
        <Outlet />
      </Suspense>
    );
  }
  return <OrganizationOutletLayout />;
};

const UserOutletLayout = () => (
  <Suspense fallback={<OutletFallback />}>
    <UserLayout>
      <Suspense fallback={<OutletFallback />}>
        <Outlet />
      </Suspense>
    </UserLayout>
  </Suspense>
);

// Root route: org subdomain → public booking site; main host → marketing home.
const OrganisationRootRoute = () =>
  isOrganisationSubdomainHost(window.location.host) ? (
    <Suspense fallback={<RouteChunkFallback />}>
      <CustomDomainRedirect />
    </Suspense>
  ) : (
    <Suspense fallback={<RouteChunkFallback />}>
      <Index />
    </Suspense>
  );

const DashboardRedirect = () => {
  const { isAuthenticated, authReady, user, userType } = useAuth();
  if (!authReady) return <RouteChunkFallback />;
  if (!isAuthenticated) return <Navigate to="/login" replace />;
  if (user?.isSuperAdmin) {
    return <Navigate to="/super-admin" replace />;
  }
  if (userType === "organization" && (user?.organisationid ?? 0) > 0) {
    return <Navigate to="/organization/dashboard" replace />;
  }
  return <Navigate to="/user/dashboard" replace />;
};

// Routes component that uses the protected route - this will be used after AuthProvider is established
const AppRoutes = () => {
  return (
    <Suspense fallback={<RouteChunkFallback />}>
      <Routes>
        <Route path="/" element={<OrganisationRootRoute />} />
        <Route path="/dashboard" element={<DashboardRedirect />} />
        <Route path="/login" element={<Suspense fallback={<RouteChunkFallback />}><EnsureAuthOnMainHost><Login /></EnsureAuthOnMainHost></Suspense>} />
        <Route path="/admin/login" element={<Suspense fallback={<RouteChunkFallback />}><AdminLogin /></Suspense>} />
        <Route path="/admin" element={<Suspense fallback={<RouteChunkFallback />}><AdminDashboard /></Suspense>} />
        {/* Super admin console: layout/sidebar stay mounted; only Outlet pages lazy-load. */}
        <Route
          path="/super-admin"
          element={
            <SuperAdminRoute>
              <SuperAdminLayout />
            </SuperAdminRoute>
          }
        >
          <Route index element={<SuperAdminDashboard />} />
          <Route path="organisations" element={<SuperAdminOrganisations />} />
          <Route path="organisations/:id/edit" element={<SuperAdminOrganisationEdit />} />
          <Route path="organisations/:id" element={<SuperAdminOrganisationDetail />} />
          <Route path="locations" element={<SuperAdminLocations />} />
          <Route path="locations/:id" element={<SuperAdminLocationDetail />} />
          <Route path="users" element={<SuperAdminUsers />} />
          <Route path="tickets" element={<SuperAdminSupportTickets />} />
          <Route path="reference" element={<SuperAdminReferenceData />} />
          <Route path="reports" element={<SuperAdminReports />} />
          <Route path="reports/:id" element={<SuperAdminReportBuilder />} />
          <Route path="appointments" element={<Navigate to="/super-admin" replace />} />
        </Route>
        <Route path="/register" element={<Suspense fallback={<RouteChunkFallback />}><EnsureAuthOnMainHost><Register /></EnsureAuthOnMainHost></Suspense>} />
        {/* Business onboarding: web → org shell + Setup sidebar; native → standalone forms */}
        <Route
          element={
            <Suspense fallback={<RouteChunkFallback />}>
              <EnsureAuthOnMainHost>
                <ProtectedRouteWrapper redirectTo="/login">
                  {Capacitor.isNativePlatform() ? (
                    <RegisterOnboardingOutletLayout />
                  ) : (
                    <OrganizationRouteWrapper>
                      <RegisterOnboardingOutletLayout />
                    </OrganizationRouteWrapper>
                  )}
                </ProtectedRouteWrapper>
              </EnsureAuthOnMainHost>
            </Suspense>
          }
        >
          <Route path="/register/business" element={<RegisterBusinessProfile />} />
          <Route path="/register/location" element={<RegisterBusinessLocation />} />
          <Route path="/register/offerings" element={<RegisterBusinessOfferings />} />
          <Route path="/register/create" element={<RegisterBusinessCreateItems />} />
          <Route path="/register/website" element={<RegisterBusinessWebsite />} />
          <Route path="/register/domain" element={<RegisterBusinessDomain />} />
          <Route path="/register/complete" element={<RegisterBusinessComplete />} />
        </Route>
        <Route path="/otp" element={<Suspense fallback={<RouteChunkFallback />}><EnsureAuthOnMainHost><OtpVerification /></EnsureAuthOnMainHost></Suspense>} />
        <Route path="/plans" element={<PricingPlans />} />
        <Route path="/pricing" element={<Navigate to="/plans" replace />} />
        <Route path="/about" element={<Navigate to="/" replace />} />
        <Route path="/demo" element={<DemoRequest />} />
        <Route path="/use-cases" element={<UseCases />} />
        <Route path="/features" element={<Features />} />
        <Route path="/contact" element={<Contact />} />
        <Route path="/help" element={<HelpCenter />} />
        <Route path="/blog" element={<Blog />} />
        <Route path="/terms" element={<Terms />} />
        <Route path="/privacy" element={<Privacy />} />
        <Route path="/delete-account" element={<DeleteAccount />} />
        <Route path="/deleteaccount" element={<Navigate to="/delete-account" replace />} />

        {/* Top-level legacy shortcuts */}
        <Route path="/bookings" element={<DashboardRedirect />} />
        <Route path="/customers" element={<Navigate to="/organization/clients" replace />} />
        
        {/* Public routes - accessible without login */}
        <Route path="/explore-services" element={<ExploreServices />} />
        <Route path="/explore" element={<ExploreServices />} />
        <Route path="/events" element={<PublicBrowseEventsPage />} />
        <Route path="/services" element={<PublicBrowseServicesPage />} />
        <Route path="/organisations" element={<PublicBrowseOrganisationsPage />} />
        <Route path="/turf" element={<TurfDirectoryPage />} />
        {/* Public org browse detail — must NOT collide with /organization/* admin paths */}
        <Route path="/explore/organization/:id" element={<OrganizationDetail />} />
        <Route path="/public/organization/:id" element={<OrganizationDetail />} />
        <Route path="/org/template/:orgId/:templateType" element={<OrganizationTemplate />} />
        <Route path="/public/org/:organizationId" element={<OrganizationPublicPage />} />
        <Route path="/template/:templateId" element={<DynamicTemplatePage />} />
        
        {/* User routes - all protected with proper paths */}
        <Route
          path="/user"
          element={
            <ProtectedRouteWrapper redirectTo="/login">
              <UserOutletLayout />
            </ProtectedRouteWrapper>
          }
        >
          <Route index element={<UserDashboard />} />
          <Route path="dashboard" element={<UserDashboard />} />
          <Route path="appointments" element={<UserAppointments />} />
          <Route path="profile" element={<UserProfile />} />
          <Route path="settings" element={<UserSettings />} />
          <Route path="events" element={<UserEvents />} />
          <Route path="my-event-bookings" element={<MyEventBookings />} />
          <Route path="my-room-bookings" element={<MyEventBookings />} />
          <Route path="rooms" element={<Navigate to="/user/my-room-bookings" replace />} />
        </Route>
        <Route path="/user/events/:eventId/book" element={<EventBookingPage />} />
        <Route path="/book" element={<RoomBookingPage />} />
        <Route path="/book-appointment/:organisationId/:organisationLocationId" element={<AppointmentBooking />} />
        
        {/* Legacy user routes - redirect to new paths */}
        <Route path="/profile" element={<Navigate to="/user/profile" replace />} />
        <Route path="/settings" element={<Navigate to="/user/settings" replace />} />
        
        {/* Organization routes - all protected with onboarding guard */}
        {/* Dynamic organization routes must come before static ones */}
        <Route
          path="/organization"
          element={
            <ProtectedRouteWrapper redirectTo="/login">
              <OrganizationRouteWrapper>
                <OrganizationOutletLayout />
              </OrganizationRouteWrapper>
            </ProtectedRouteWrapper>
          }
        >
          <Route path="dashboard" element={<OrganizationDashboard />} />
          <Route path="reports" element={<OrganizationReports />} />
          <Route path="reports/:id" element={<OrganizationReportRunner />} />
          <Route path="onboarding" element={<OrganizationOnboardingWizard />} />
          <Route path="custom-domain" element={<CustomDomainScreen />} />
          <Route path="timing" element={<TimingScreen />} />
          <Route path="services" element={<OrganizationServices />} />
          <Route path="appointments/:id/record" element={<AppointmentRecordPage />} />
          <Route path="appointments" element={<OrganizationAppointments />} />
          {/* Legacy / demo paths — never show City Medical Center mock */}
          <Route path="bookings" element={<Navigate to="/organization/appointments" replace />} />
          <Route path="customers" element={<Navigate to="/organization/clients" replace />} />
          <Route path="calendar" element={<Navigate to="/organization/appointments" replace />} />
          <Route
            path="event-bookings"
            element={<Navigate to="/organization/appointments?kind=events" replace />}
          />
          {crmFeatures.enabled ? (
            <>
              <Route path="crm" element={<CrmLayout />}>
                {/* BUG-49: CRM hub redirects to leads until KPI dashboard is ready */}
                <Route index element={<Navigate to="/organization/crm/contacts" replace />} />
                <Route path="contacts" element={<OrganizationLeads />} />
                <Route path="leads" element={<Navigate to="/organization/crm/contacts" replace />} />
                {/* BUG-46 / BUG-47: unfinished CRM boards → leads */}
                <Route path="pipeline" element={<Navigate to="/organization/crm/contacts" replace />} />
                <Route path="tasks" element={<Navigate to="/organization/crm/contacts" replace />} />
                <Route path="whatsapp/inbox" element={<CrmUnifiedInbox />} />
                <Route path="inbox" element={<Navigate to="/organization/crm/whatsapp/inbox" replace />} />
                <Route path="email-campaigns" element={<CrmEmailCampaigns />} />
                <Route path="whatsapp-campaigns" element={<CrmWhatsAppCampaigns />} />
                <Route path="whatsapp/automations" element={<CrmWhatsAppAutomations />} />
                <Route path="templates" element={<CrmWhatsAppTemplates />} />
                <Route path="whatsapp/templates" element={<Navigate to="/organization/crm/templates" replace />} />
                {/* BUG-59: legacy / missing CRM deep links */}
                <Route path="settings" element={<EmailIntegrationSettings />} />
                <Route path="segments" element={<Navigate to="/organization/crm/contacts" replace />} />
                <Route path="whatsapp/settings" element={<WhatsAppIntegrationSettings />} />
                <Route path="email/settings" element={<EmailIntegrationSettings />} />
                <Route path="reports" element={<CrmWhatsAppCampaignReports />} />
                <Route path="business-profile" element={<CrmBusinessDiscovery />} />
                <Route path="catalogue" element={<CrmCatalogue />} />
                <Route path="sales-profile" element={<CrmCatalogue />} />
                <Route path="clients" element={<Navigate to="/organization/clients" replace />} />
              </Route>
              <Route path="leads" element={<Navigate to="/organization/crm/contacts" replace />} />
            </>
          ) : (
            <>
              <Route path="crm" element={<Navigate to="/organization/dashboard" replace />} />
              <Route path="crm/*" element={<Navigate to="/organization/dashboard" replace />} />
              <Route path="leads" element={<Navigate to="/organization/dashboard" replace />} />
              <Route path="leads/*" element={<Navigate to="/organization/dashboard" replace />} />
            </>
          )}
          <Route path="loyalty" element={<Navigate to="/organization/profile?tab=loyalty" replace />} />
          <Route
            path="locations"
            element={<Navigate to="/organization/profile?tab=location" replace />}
          />
          <Route path="staff" element={<StaffManagement />} />
          <Route
            path="staff/add"
            element={<Navigate to="/organization/profile?tab=staff" replace />}
          />
          <Route path="templates" element={<OrganizationTemplates />} />
          <Route path="template-builder" element={<TemplateBuilder />} />
          <Route path="settings" element={<Navigate to="/organization/profile" replace />} />
          <Route path="profile" element={<OrganizationProfile />} />
          <Route path="reference-values" element={<ReferenceValuesPage />} />
          <Route path="payment-settings" element={<PaymentSettings />} />
          <Route path="booking-page" element={<Navigate to="/organization/profile?tab=templates" replace />} />
          <Route path="clients" element={<ClientManagement />} />
          <Route path="clients/on-spot-registration" element={<OnSpotRegistration />} />
          <Route path="clients/:clientId/book" element={<ClientBookAppointment />} />
          <Route path="hospitality" element={<HospitalityContentPage />} />
          <Route path="assets" element={<OrganizationAssets />} />
          {SOCIAL_ACCOUNTS_ENABLED ? (
            <Route path="social" element={<SocialLayout />}>
              <Route index element={<Navigate to="/organization/social/calendar" replace />} />
              <Route path="accounts" element={<SocialAccounts />} />
              <Route path="compose" element={<SocialComposer />} />
              <Route path="calendar" element={<SocialCalendar />} />
            </Route>
          ) : (
            <>
              <Route path="social" element={<Navigate to="/organization/dashboard" replace />} />
              <Route path="social/*" element={<Navigate to="/organization/dashboard" replace />} />
            </>
          )}
          <Route path="organisation" element={<OrganisationLegacyRedirect />} />
          <Route path="rooms" element={<Navigate to="/organization/hospitality" replace />} />
          <Route path="rooms/definitions" element={<RoomDefinitionsPage />} />
          <Route path="rooms/status" element={<RoomStatusPage />} />
          <Route path="*" element={<NotFound />} />
        </Route>
        
        {/* Catch-all route */}
        <Route path="*" element={<NotFound />} />
      </Routes>
    </Suspense>
  );
};

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1, // Only retry once by default
      retryDelay: 2000, // 2 second delay between retries
      staleTime: 30000, // 30 seconds
      gcTime: 60000, // 1 minute (formerly cacheTime)
      refetchOnWindowFocus: false, // Prevent constant refetching
    },
  },
});

/** Syncs safe-area CSS vars on native; initializes native Google Sign-In (WebView GIS often fails). */
function NativeBootstrap({ children }: { children: ReactNode }) {
  const location = useLocation();
  const skipNativeGoogle = isPublicBookingPagePath(location.pathname);
  useSafeArea();

  useEffect(() => {
    if (skipNativeGoogle) return;
    if (!Capacitor.isNativePlatform()) return;
    let cancelled = false;
    (async () => {
      try {
        const { initializeNativeGoogleAuth } = await import("@/utils/capacitorGoogleAuth.util");
        if (cancelled) return;
        await initializeNativeGoogleAuth();
      } catch (e) {
        console.warn("Native GoogleAuth initialize:", e);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [skipNativeGoogle]);

  return <>{children}</>;
}

const FAST_PUBLIC_ROUTES = new Set([
  "/",
  "/features",
  "/plans",
  "/use-cases",
  "/demo",
  "/explore",
  "/services",
  "/events",
  "/organisations",
  "/help",
  "/contact",
  "/blog",
  "/privacy",
  "/terms",
  "/turf",
]);

function canBypassAppChrome(pathname: string): boolean {
  if (isPublicBookingPagePath(pathname)) return true;
  if (FAST_PUBLIC_ROUTES.has(pathname) || pathname.startsWith("/book-appointment/")) {
    try {
      return !localStorage.getItem("auth_token");
    } catch {
      return true;
    }
  }
  return false;
}

/** Auth stays mounted so template → booking navigation keeps the session. Heavy chrome is deferred. */
function AppShell() {
  const location = useLocation();
  useLayoutEffect(() => {
    syncClarityRoute(location.pathname, undefined, getPageArea);
  }, [location.pathname]);
  useEffect(() => {
    syncAnalyticsRoute(location.pathname);
  }, [location.pathname]);
  const skipChrome = canBypassAppChrome(location.pathname);
  const routes = (
    <AppErrorBoundary resetKey={location.pathname}>
      <AppRoutes />
    </AppErrorBoundary>
  );

  return (
    <NativeBootstrap>
      <AuthProvider>
        {/* Root toasters so success toasts fire even before FullAppChrome mounts (BUG-21). */}
        <Toaster />
        <Sonner />
        {skipChrome ? (
          routes
        ) : (
          <Suspense fallback={<RouteChunkFallback />}>
            <FullAppChrome>{routes}</FullAppChrome>
          </Suspense>
        )}
      </AuthProvider>
    </NativeBootstrap>
  );
}

const routerBasename =
  import.meta.env.BASE_URL === "/"
    ? undefined
    : import.meta.env.BASE_URL.replace(/\/$/, "");

const App = () => (
  <GoogleOAuthProvider clientId={GOOGLE_WEB_CLIENT_ID}>
    <QueryClientProvider client={queryClient}>
      <BrowserRouter basename={routerBasename}>
        <SafeArea
          className="min-h-dvh min-h-screen"
          padding={Capacitor.isNativePlatform() ? "all" : "none"}
        >
          <AppErrorBoundary>
            <AppShell />
          </AppErrorBoundary>
        </SafeArea>
      </BrowserRouter>
    </QueryClientProvider>
  </GoogleOAuthProvider>
);

export default App;
