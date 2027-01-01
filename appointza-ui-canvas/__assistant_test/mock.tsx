const params = new URLSearchParams(location.search);

export const useAuth = () => ({
  user: { organisationid: 35 },
  isAuthenticated: true,
  authReady: true,
  userType: "organization",
  canSwitchMode: false,
  isSuperAdmin: false,
});

export const useOnboardingStatus = () => ({
  hasCustomDomain: true,
  hasServices: true,
  hasWebsite: true,
  hasTiming: true,
  isComplete: params.get("onboarding") !== "1",
  isLoading: false,
  nextStep: null,
  backendState: null,
});

export const useOrganisationCatalogOfferings = () => ({
  offerings: ["services"],
  offersServices: true,
  offersEvents: false,
  offersRooms: false,
  isLoading: false,
});

export const assistantService = {
  async chat() {
    return {
      conversationId: "test",
      message: "This is a test assistant response.",
      actions: [],
      suggestions: [],
    };
  },
  async confirm() {
    return { conversationId: "test", message: "Confirmed", actions: [], suggestions: [] };
  },
};

export const supportTicketService = { async create() { return { id: 1 }; } };
export const OrganizationSidebarLocation = () => null;
export const OrgTemplateAssetsProvider = ({ children }: any) => <>{children}</>;
export const Seo = () => null;
export default function Empty() { return null; }
