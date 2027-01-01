import { UserTypeUtil } from "@/utils/userType.util";
import { useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Loader2, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { useAuth } from "@/contexts/AuthContext";
import { useToast } from "@/hooks/use-toast";
import { PHASE1_NETWORKS, type SocialAccountDto } from "@/models/social.model";
import { SocialService } from "@/services/social.service";
import { canStaffManageSocialAccounts } from "@/utils/socialCaption.util";

const api = new SocialService();

function healthLabel(account?: SocialAccountDto) {
  if (!account) return "Not connected";
  if (account.status === "needs_reconnect" || account.health === "needs_reconnect") return "Needs reconnect";
  if (account.expiry_warning || account.health === "expiry_warning") return "Expiry warning";
  if (account.status === "disabled") return "Disabled";
  return "Connected";
}

export default function SocialAccounts() {
  const { user } = useAuth();
  const { toast } = useToast();
  const [params] = useSearchParams();
  const [accounts, setAccounts] = useState<SocialAccountDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState<string | null>(null);
  const [bskyId, setBskyId] = useState("");
  const [bskyPass, setBskyPass] = useState("");
  const ownerCanManage = canStaffManageSocialAccounts(UserTypeUtil.isStaff(user));

  const byNetwork = useMemo(() => {
    const map = new Map<string, SocialAccountDto>();
    for (const account of accounts) map.set(account.network, account);
    return map;
  }, [accounts]);

  const load = async () => {
    setLoading(true);
    try {
      setAccounts(await api.listAccounts());
    } catch (error) {
      toast({ title: "Could not load social accounts", description: String(error), variant: "destructive" });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void load();
    const oauth = params.get("oauth");
    if (oauth === "connected") toast({ title: "Social account connected" });
    if (oauth === "error") toast({ title: "OAuth failed", description: params.get("message") || "", variant: "destructive" });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const connect = async (network: string) => {
    if (!ownerCanManage) {
      toast({ title: "Owner only", description: "Only the organisation owner can connect social accounts.", variant: "destructive" });
      return;
    }
    setBusy(network);
    try {
      if (network === "bluesky") {
        if (!bskyId.trim() || !bskyPass.trim()) {
          throw new Error("Enter your Bluesky handle and app password.");
        }
        await api.connectBluesky(bskyId.trim(), bskyPass.trim());
        setBskyPass("");
      } else {
        const start = await api.startOAuth(network);
        if (start.sandbox || !start.authorize_url) {
          const label = PHASE1_NETWORKS.find((n) => n.id === network)?.label || network;
          const keys = network === "linkedin"
            ? "linkedin_client_id and linkedin_client_secret"
            : "meta_app_id and meta_app_secret";
          throw new Error(`${label} is not configured for real accounts. Set ${keys} under ApplicationSettings:salespilot on the server and restart the backend.`);
        }
        window.location.href = start.authorize_url;
        return;
      }
      await load();
    } catch (error) {
      toast({ title: "Connect failed", description: String(error), variant: "destructive" });
    } finally {
      setBusy(null);
    }
  };

  if (loading) {
    return (
      <div className="flex min-h-[30vh] items-center justify-center">
        <Loader2 className="h-6 w-6 animate-spin text-[#528ff0]" />
      </div>
    );
  }

  return (
    <div className="grid gap-4 md:grid-cols-2">
      {PHASE1_NETWORKS.map((network) => {
        const account = byNetwork.get(network.id);
        return (
          <Card key={network.id} className="border-[#e6eaf0] shadow-none">
            <CardHeader>
              <div className="flex items-start justify-between gap-3">
                <div>
                  <CardTitle className="text-base">{network.label}</CardTitle>
                  <CardDescription>
                    {account ? `${account.display_name} ${account.handle ? `· ${account.handle}` : ""}` : "Not connected"}
                  </CardDescription>
                </div>
                <Badge variant={account?.status === "connected" ? "default" : "secondary"}>{healthLabel(account)}</Badge>
              </div>
            </CardHeader>
            <CardContent className="space-y-3">
              {network.id === "bluesky" && !account && ownerCanManage ? (
                <div className="grid gap-2">
                  <Input placeholder="Bluesky handle" value={bskyId} onChange={(e) => setBskyId(e.target.value)} />
                  <Input placeholder="App password" type="password" value={bskyPass} onChange={(e) => setBskyPass(e.target.value)} />
                </div>
              ) : null}
              <div className="flex flex-wrap gap-2">
                {ownerCanManage ? (
                  <Button size="sm" onClick={() => void connect(network.id)} disabled={busy === network.id}>
                    {account ? "Reconnect" : "Connect"}
                  </Button>
                ) : (
                  <p className="text-xs text-[#6b7280]">Ask the owner to connect or reconnect this network.</p>
                )}
                {account ? (
                  <>
                    <Button size="sm" variant="outline" onClick={() => void api.health(account.id).then(load)}>
                      <RefreshCw className="mr-1 size-3.5" /> Health check
                    </Button>
                    {ownerCanManage ? (
                      <>
                        <Button size="sm" variant="outline" onClick={() => void api.toggle(account.id, account.status === "disabled").then(load)}>
                          {account.status === "disabled" ? "Enable" : "Disable"}
                        </Button>
                        <Button size="sm" variant="outline" onClick={() => void api.disconnect(account.id).then(load)}>
                          Disconnect
                        </Button>
                      </>
                    ) : null}
                  </>
                ) : null}
              </div>
            </CardContent>
          </Card>
        );
      })}
    </div>
  );
}
