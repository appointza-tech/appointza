import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { useToast } from "@/hooks/use-toast";
import { SocialService } from "@/services/social.service";
import type { SocialPostDto } from "@/models/social.model";

const api = new SocialService();

type ViewMode = "month" | "week" | "list";

function startOfWeek(date: Date) {
  const d = new Date(date);
  const day = d.getDay();
  d.setDate(d.getDate() - day);
  d.setHours(0, 0, 0, 0);
  return d;
}

function addDays(date: Date, days: number) {
  const d = new Date(date);
  d.setDate(d.getDate() + days);
  return d;
}

function postDate(post: SocialPostDto) {
  return new Date(post.scheduled_at || post.created_at);
}

export default function SocialCalendar() {
  const { toast } = useToast();
  const [view, setView] = useState<ViewMode>("month");
  const [cursor, setCursor] = useState(() => new Date());
  const [posts, setPosts] = useState<SocialPostDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [active, setActive] = useState<SocialPostDto | null>(null);
  const [rescheduleAt, setRescheduleAt] = useState("");

  const range = useMemo(() => {
    if (view === "week") {
      const from = startOfWeek(cursor);
      return { from, to: addDays(from, 7) };
    }
    const from = new Date(cursor.getFullYear(), cursor.getMonth(), 1);
    const to = new Date(cursor.getFullYear(), cursor.getMonth() + 1, 1);
    return { from, to };
  }, [cursor, view]);

  const load = async () => {
    setLoading(true);
    try {
      const from = view === "list" ? addDays(new Date(), -30) : range.from;
      const to = view === "list" ? addDays(new Date(), 60) : range.to;
      setPosts(
        await api.calendar({
          from_utc: from.toISOString(),
          to_utc: to.toISOString(),
        }),
      );
    } catch (error) {
      toast({ title: "Could not load calendar", description: String(error), variant: "destructive" });
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void load();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [view, cursor.getMonth(), cursor.getFullYear(), cursor.getDate()]);

  const days = useMemo(() => {
    if (view === "week") return Array.from({ length: 7 }, (_, i) => addDays(range.from, i));
    const first = new Date(cursor.getFullYear(), cursor.getMonth(), 1);
    const start = startOfWeek(first);
    return Array.from({ length: 42 }, (_, i) => addDays(start, i));
  }, [cursor, range.from, view]);

  const retry = async () => {
    if (!active) return;
    try {
      const updated = await api.retryFailed(active.id);
      setActive(updated);
      await load();
      toast({ title: "Retry queued for failed targets only" });
    } catch (error) {
      toast({ title: "Retry failed", description: String(error), variant: "destructive" });
    }
  };

  const reschedule = async () => {
    if (!active || !rescheduleAt) return;
    try {
      const updated = await api.reschedule(active.id, new Date(rescheduleAt).toISOString(), active.scheduled_tz || "Asia/Kolkata");
      setActive(updated);
      await load();
      toast({ title: "Post rescheduled" });
    } catch (error) {
      toast({ title: "Could not reschedule", description: String(error), variant: "destructive" });
    }
  };

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex gap-2">
          {(["month", "week", "list"] as ViewMode[]).map((mode) => (
            <Button key={mode} size="sm" variant={view === mode ? "default" : "outline"} onClick={() => setView(mode)}>
              {mode}
            </Button>
          ))}
        </div>
        <div className="flex gap-2">
          <Button size="sm" variant="outline" onClick={() => setCursor(addDays(cursor, view === "week" ? -7 : -30))}>
            Previous
          </Button>
          <Button size="sm" variant="outline" onClick={() => setCursor(new Date())}>
            Today
          </Button>
          <Button size="sm" variant="outline" onClick={() => setCursor(addDays(cursor, view === "week" ? 7 : 30))}>
            Next
          </Button>
          <Button size="sm" asChild>
            <Link to="/organization/social/compose">New post</Link>
          </Button>
        </div>
      </div>

      {loading ? (
        <div className="flex min-h-[30vh] items-center justify-center">
          <Loader2 className="h-6 w-6 animate-spin text-[#528ff0]" />
        </div>
      ) : view === "list" ? (
        <div className="space-y-2">
          {posts.map((post) => (
            <button
              key={post.id}
              type="button"
              className="flex w-full items-start justify-between rounded-md border border-[#e6eaf0] bg-white p-3 text-left"
              onClick={() => setActive(post)}
            >
              <div>
                <p className="text-sm font-medium text-[#1a1a1a]">{post.body || "(no caption)"}</p>
                <p className="text-xs text-[#6b7280]">{postDate(post).toLocaleString()} · {post.scheduled_tz}</p>
              </div>
              <Badge>{post.status}</Badge>
            </button>
          ))}
        </div>
      ) : (
        <div className="grid grid-cols-7 gap-1">
          {days.map((day) => {
            const dayPosts = posts.filter((post) => postDate(post).toDateString() === day.toDateString());
            return (
              <div key={day.toISOString()} className="min-h-[96px] rounded-md border border-[#e6eaf0] bg-white p-1.5">
                <p className="text-[11px] text-[#6b7280]">{day.getDate()}</p>
                {dayPosts.map((post) => (
                  <button
                    key={post.id}
                    type="button"
                    className="mt-1 block w-full truncate rounded bg-[#eef4ff] px-1 py-0.5 text-left text-[11px] text-[#1a1a1a]"
                    onClick={() => setActive(post)}
                  >
                    {post.status}: {post.body || "Post"}
                  </button>
                ))}
              </div>
            );
          })}
        </div>
      )}

      <Dialog open={!!active} onOpenChange={(open) => !open && setActive(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Post details</DialogTitle>
          </DialogHeader>
          {active ? (
            <div className="space-y-3">
              <p className="text-sm">{active.body}</p>
              <Badge>{active.status}</Badge>
              <div className="space-y-2">
                {active.targets.map((target) => (
                  <div key={target.id} className="rounded-md border border-[#e6eaf0] p-2 text-sm">
                    <div className="flex items-center justify-between">
                      <span>
                        {target.account_name} · {target.network}
                      </span>
                      <Badge variant="secondary">{target.status}</Badge>
                    </div>
                    {target.permalink ? (
                      <a className="text-xs text-[#528ff0]" href={target.permalink} target="_blank" rel="noreferrer">
                        Open permalink
                      </a>
                    ) : null}
                    {target.last_error_message ? <p className="text-xs text-red-600">{target.last_error_message}</p> : null}
                  </div>
                ))}
              </div>
              {active.targets.some((t) => t.status === "failed") ? (
                <Button onClick={() => void retry()}>Retry Failed</Button>
              ) : null}
              <div className="flex gap-2">
                <Input type="datetime-local" value={rescheduleAt} onChange={(e) => setRescheduleAt(e.target.value)} />
                <Button variant="outline" onClick={() => void reschedule()}>
                  Reschedule
                </Button>
              </div>
              <p className="text-xs text-[#6b7280]">Timezone: {active.scheduled_tz || "Asia/Kolkata"}</p>
            </div>
          ) : null}
        </DialogContent>
      </Dialog>
    </div>
  );
}
