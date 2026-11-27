import { Suspense, lazy, type ReactNode } from "react";
import { useLocation } from "react-router-dom";
import { Toaster } from "@/components/ui/toaster";
import { Toaster as Sonner } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { LocationProvider } from "@/contexts/LocationContext";
import { GlobalIdProvider } from "@/contexts/GlobalIdContext";
import { useAuth } from "@/contexts/AuthContext";
import { shouldEnableFirebasePush } from "@/utils/firebasePushGate.util";
import { AssistantWidget } from "@/components/ai-assistant/AssistantWidget";

const FirebasePushBootstrap = lazy(
  () => import("@/components/notifications/FirebasePushBootstrap"),
);

const OrgAssistantGate = () => {
  const { isAuthenticated, authReady, userType, canSwitchMode } = useAuth();
  const location = useLocation();

  if (!authReady || !isAuthenticated) return null;
  if (userType !== "organization" && !canSwitchMode) return null;
  if (!location.pathname.startsWith("/organization")) return null;

  return <AssistantWidget />;
};

const FirebasePushGate = () => {
  const location = useLocation();
  const { isAuthenticated, authReady } = useAuth();

  if (!authReady) {
    return null;
  }

  if (!shouldEnableFirebasePush(location.pathname, isAuthenticated)) {
    return null;
  }

  return (
    <Suspense fallback={null}>
      <FirebasePushBootstrap />
    </Suspense>
  );
};

/** Dashboard/app chrome — not mounted on public template surfaces. */
export default function FullAppChrome({ children }: { children: ReactNode }) {
  return (
    <LocationProvider>
      <GlobalIdProvider>
        <TooltipProvider>
          <FirebasePushGate />
          <OrgAssistantGate />
          <Toaster />
          <Sonner />
          {children}
        </TooltipProvider>
      </GlobalIdProvider>
    </LocationProvider>
  );
}
