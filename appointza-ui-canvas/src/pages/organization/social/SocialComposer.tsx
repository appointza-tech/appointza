import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { Checkbox } from "@/components/ui/checkbox";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { useToast } from "@/hooks/use-toast";
import { SocialService } from "@/services/social.service";
import type { SocialAccountDto, SocialBookingLinksDto, SocialMediaAssetDto } from "@/models/social.model";
import { captionIssue, countGraphemes, insertBookingLink, NETWORK_LIMITS } from "@/utils/socialCaption.util";

const api = new SocialService();

export default function SocialComposer() {
  const { toast } = useToast();
  const [accounts, setAccounts] = useState<SocialAccountDto[]>([]);
  const [selected, setSelected] = useState<string[]>([]);
  const [body, setBody] = useState("");
  const [overrides, setOverrides] = useState<Record<string, string>>({});
  const [media, setMedia] = useState<SocialMediaAssetDto[]>([]);
  const [links, setLinks] = useState<SocialBookingLinksDto | null>(null);
  const [scheduledLocal, setScheduledLocal] = useState("");
  const [tz] = useState("Asia/Kolkata");
  const [saving, setSaving] = useState(false);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    void (async () => {
      try {
        const [acc, booking] = await Promise.all([api.listAccounts(), api.bookingLinks()]);
        setAccounts(acc.filter((a) => a.status === "connected"));
        setLinks(booking);
      } catch (error) {
        toast({ title: "Could not load composer", description: String(error), variant: "destructive" });
      } finally {
        setLoading(false);
      }
    })();
  }, [toast]);

  const selectedAccounts = useMemo(
    () => accounts.filter((a) => selected.includes(a.id)),
    [accounts, selected],
  );

  const toggleAccount = (id: string, checked: boolean) => {
    setSelected((prev) => (checked ? [...prev, id] : prev.filter((x) => x !== id)));
  };

  const onUpload = async (file?: File | null) => {
    if (!file) return;
    try {
      const asset = await api.uploadMedia(file, "");
      setMedia((prev) => [...prev, asset]);
    } catch (error) {
      toast({ title: "Upload failed", description: String(error), variant: "destructive" });
    }
  };

  const save = async (mode: "draft" | "scheduled" | "now") => {
    if (selectedAccounts.length === 0) {
      toast({ title: "Select at least one account", variant: "destructive" });
      return;
    }
    setSaving(true);
    try {
      const scheduled_at =
        mode === "now"
          ? new Date().toISOString()
          : scheduledLocal
            ? new Date(scheduledLocal).toISOString()
            : null;
      await api.createPost({
        body,
        status: mode === "draft" ? "draft" : "scheduled",
        scheduled_at,
        scheduled_tz: tz,
        targets: selectedAccounts.map((account) => ({
          social_account_id: account.id,
          body_override: overrides[account.network] || null,
        })),
        media_asset_ids: media.map((m) => m.id),
        publish_now: mode === "now",
      });
      toast({ title: mode === "draft" ? "Draft saved" : mode === "now" ? "Publishing started" : "Post scheduled" });
      setBody("");
      setOverrides({});
      setMedia([]);
    } catch (error) {
      toast({ title: "Could not save post", description: String(error), variant: "destructive" });
    } finally {
      setSaving(false);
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
    <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_280px]">
      <div className="space-y-4 rounded-lg border border-[#e6eaf0] bg-white p-4">
        <div>
          <Label>Publish to</Label>
          <div className="mt-2 grid gap-2 sm:grid-cols-2">
            {accounts.length === 0 ? (
              <p className="text-sm text-[#6b7280]">
                No connected accounts. <Link className="text-[#528ff0]" to="/organization/social/accounts">Connect a network</Link>
              </p>
            ) : (
              accounts.map((account) => (
                <label key={account.id} className="flex items-center gap-2 text-sm">
                  <Checkbox
                    checked={selected.includes(account.id)}
                    onCheckedChange={(checked) => toggleAccount(account.id, checked === true)}
                  />
                  <span>
                    {account.display_name} · {account.network}
                  </span>
                </label>
              ))
            )}
          </div>
        </div>

        <div>
          <div className="mb-2 flex items-center justify-between gap-2">
            <Label>Caption</Label>
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setBody((prev) => insertBookingLink(prev, links?.booking_url || ""))}
              disabled={!links?.booking_url}
            >
              Insert Booking Link
            </Button>
          </div>
          <Textarea value={body} onChange={(e) => setBody(e.target.value)} rows={7} placeholder="Write a post for your customers…" />
          <p className="mt-1 text-xs text-[#6b7280]">{countGraphemes(body)} graphemes</p>
        </div>

        {selectedAccounts.length > 0 ? (
          <Tabs defaultValue={selectedAccounts[0].network}>
            <TabsList className="flex flex-wrap">
              {selectedAccounts.map((account) => (
                <TabsTrigger key={account.id} value={account.network}>
                  {account.network}
                </TabsTrigger>
              ))}
            </TabsList>
            {selectedAccounts.map((account) => {
              const caption = overrides[account.network] ?? body;
              const issue = captionIssue(account.network, caption, media.length);
              const max = NETWORK_LIMITS[account.network]?.max ?? 0;
              return (
                <TabsContent key={account.id} value={account.network} className="space-y-2">
                  <Textarea
                    value={overrides[account.network] ?? ""}
                    onChange={(e) => setOverrides((prev) => ({ ...prev, [account.network]: e.target.value }))}
                    rows={5}
                    placeholder="Optional per-network caption override"
                  />
                  <p className={`text-xs ${issue ? "text-red-600" : "text-[#6b7280]"}`}>
                    {countGraphemes(caption)} / {max}
                    {issue ? ` · ${issue}` : ""}
                  </p>
                </TabsContent>
              );
            })}
          </Tabs>
        ) : null}

        <div>
          <Label>Media</Label>
          <Input className="mt-2" type="file" accept="image/*,video/mp4,application/pdf" onChange={(e) => void onUpload(e.target.files?.[0])} />
          <div className="mt-2 flex flex-wrap gap-2">
            {media.map((item) => (
              <div key={item.id} className="rounded-md border border-[#e6eaf0] p-2 text-xs">
                <div>{item.kind}</div>
                <Input
                  className="mt-1 h-8"
                  placeholder="Alt text"
                  value={item.alt_text}
                  onChange={(e) =>
                    setMedia((prev) => prev.map((m) => (m.id === item.id ? { ...m, alt_text: e.target.value } : m)))
                  }
                />
              </div>
            ))}
          </div>
        </div>
      </div>

      <div className="space-y-3 rounded-lg border border-[#e6eaf0] bg-white p-4">
        <div>
          <Label>Schedule</Label>
          <Input className="mt-2" type="datetime-local" value={scheduledLocal} onChange={(e) => setScheduledLocal(e.target.value)} />
          <p className="mt-1 text-xs text-[#6b7280]">Timezone: {tz}</p>
        </div>
        {links?.booking_url ? (
          <p className="text-xs text-[#6b7280]">
            Booking URL: <span className="font-medium text-[#1a1a1a]">{links.booking_url}</span>
          </p>
        ) : (
          <p className="text-xs text-[#6b7280]">Set a custom domain slug to insert https://&lt;slug&gt;.appointza.com</p>
        )}
        {links?.promo_links?.length ? (
          <div className="space-y-1">
            <Label>Promo links</Label>
            {links.promo_links.slice(0, 6).map((link) => (
              <button
                key={`${link.kind}-${link.label}`}
                type="button"
                className="block w-full truncate text-left text-xs text-[#528ff0]"
                onClick={() => setBody((prev) => insertBookingLink(prev, link.url.startsWith("http") ? link.url : links.booking_url))}
              >
                {link.kind}: {link.label}
              </button>
            ))}
          </div>
        ) : null}
        <div className="flex flex-col gap-2">
          <Button variant="outline" disabled={saving} onClick={() => void save("draft")}>
            Save as Draft
          </Button>
          <Button variant="outline" disabled={saving || !scheduledLocal} onClick={() => void save("scheduled")}>
            Schedule
          </Button>
          <Button disabled={saving} onClick={() => void save("now")}>
            Publish Now
          </Button>
        </div>
      </div>
    </div>
  );
}
