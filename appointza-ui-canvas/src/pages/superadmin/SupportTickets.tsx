import { Fragment, useCallback, useEffect, useState } from "react";
import { CheckCircle2, Search, Ticket } from "lucide-react";
import { Input } from "@/components/ui/input";
import { Button } from "@/components/ui/button";
import { useToast } from "@/hooks/use-toast";
import {
  superAdminService,
  superAdminErrorMessage,
} from "@/services/superAdmin.service";
import type { SupportTicket, SupportTicketListRes } from "@/models/supportTicket.model";
import {
  ErrorBox,
  PageHeader,
  Pager,
  Pill,
  Spinner,
  formatDate,
  selectCls,
  tableCls,
  tdCls,
  thCls,
} from "@/components/superadmin/ui";

const PAGE_SIZE = 20;

export default function SuperAdminSupportTickets() {
  const { toast } = useToast();
  const [data, setData] = useState<SupportTicketListRes | null>(null);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState<"all" | "open" | "resolved">("open");
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState<number | null>(null);
  const [expandedId, setExpandedId] = useState<number | null>(null);
  const [notes, setNotes] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError("");
    try {
      setData(
        await superAdminService.listSupportTickets({
          page,
          pageSize: PAGE_SIZE,
          search: query,
          status: status === "all" ? null : status,
        }),
      );
    } catch (e) {
      setError(superAdminErrorMessage(e, "Could not load support tickets"));
    } finally {
      setLoading(false);
    }
  }, [page, query, status]);

  useEffect(() => {
    void load();
  }, [load]);

  const resolve = async (ticket: SupportTicket) => {
    setBusyId(ticket.id);
    try {
      await superAdminService.resolveSupportTicket(ticket.id, notes.trim() || undefined);
      toast({ title: `Ticket #${ticket.id} marked resolved` });
      setExpandedId(null);
      setNotes("");
      await load();
    } catch (e) {
      toast({
        title: "Could not resolve ticket",
        description: superAdminErrorMessage(e),
        variant: "destructive",
      });
    } finally {
      setBusyId(null);
    }
  };

  return (
    <>
      <PageHeader
        title="Support tickets"
        subtitle="Tickets raised from the in-app assistant chat. Mark resolved when the issue is handled."
      />
      <form
        className="mb-3 flex flex-wrap items-center gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          setPage(1);
          setQuery(search);
        }}
      >
        <div className="relative w-full max-w-sm">
          <Search
            className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-[#7a8494]"
            aria-hidden
          />
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search module, details, org, user, mobile"
            className="pl-8"
            aria-label="Search tickets"
          />
        </div>
        <select
          className={selectCls}
          value={status}
          aria-label="Filter by status"
          onChange={(e) => {
            setPage(1);
            setStatus(e.target.value as typeof status);
          }}
        >
          <option value="open">Open</option>
          <option value="resolved">Resolved</option>
          <option value="all">All</option>
        </select>
        <Button type="submit" variant="secondary" size="sm">
          Search
        </Button>
      </form>

      {error ? (
        <ErrorBox message={error} onRetry={load} />
      ) : loading && !data ? (
        <Spinner />
      ) : (
        <div className="overflow-x-auto rounded-lg border border-[#e6eaf0] bg-white">
          <table className={tableCls}>
            <thead>
              <tr>
                <th className={thCls}>Ticket</th>
                <th className={thCls}>Module</th>
                <th className={thCls}>Organisation / User</th>
                <th className={thCls}>Status</th>
                <th className={thCls}>Created</th>
                <th className={thCls}>Actions</th>
              </tr>
            </thead>
            <tbody>
              {(data?.items ?? []).length === 0 ? (
                <tr>
                  <td className={tdCls} colSpan={6}>
                    <div className="flex flex-col items-center gap-2 py-8 text-[#7a8494]">
                      <Ticket className="h-8 w-8 opacity-40" aria-hidden />
                      <p className="text-sm">No tickets match this filter.</p>
                    </div>
                  </td>
                </tr>
              ) : (
                (data?.items ?? []).map((ticket) => {
                  const openRow = expandedId === ticket.id;
                  return (
                    <Fragment key={ticket.id}>
                      <tr className="align-top hover:bg-[#f9fafc]">
                        <td className={tdCls}>
                          <button
                            type="button"
                            className="text-left font-medium text-[#2a5af5] hover:underline"
                            onClick={() =>
                              setExpandedId(openRow ? null : ticket.id)
                            }
                          >
                            #{ticket.id}
                          </button>
                          <p className="mt-1 max-w-[220px] truncate text-[12px] text-[#7a8494]">
                            {ticket.what_tried}
                          </p>
                        </td>
                        <td className={tdCls}>
                          <span className="text-[13px]">{ticket.module}</span>
                          {ticket.screen_id ? (
                            <p className="text-[11px] text-[#7a8494]">
                              screen: {ticket.screen_id}
                            </p>
                          ) : null}
                        </td>
                        <td className={tdCls}>
                          <p className="text-[13px] font-medium text-[#1a1a1a]">
                            {ticket.organisation_name || `Org #${ticket.organisation_id}`}
                          </p>
                          <p className="text-[12px] text-[#5b6572]">
                            {ticket.user_name || `User #${ticket.user_id}`}
                            {ticket.user_email ? ` · ${ticket.user_email}` : ""}
                          </p>
                          {ticket.user_mobile ? (
                            <p className="text-[12px] text-[#7a8494]">
                              {ticket.user_mobile}
                            </p>
                          ) : null}
                        </td>
                        <td className={tdCls}>
                          <Pill tone={ticket.status === "resolved" ? "green" : "amber"}>
                            {ticket.status}
                          </Pill>
                        </td>
                        <td className={tdCls}>
                          <span className="text-[12px] text-[#5b6572]">
                            {formatDate(ticket.created_at)}
                          </span>
                        </td>
                        <td className={tdCls}>
                          {ticket.status !== "resolved" ? (
                            <Button
                              type="button"
                              size="sm"
                              variant="outline"
                              disabled={busyId === ticket.id}
                              onClick={() => {
                                setExpandedId(ticket.id);
                                setNotes("");
                              }}
                            >
                              <CheckCircle2 className="mr-1 h-3.5 w-3.5" />
                              Resolve
                            </Button>
                          ) : (
                            <span className="text-[12px] text-[#7a8494]">Done</span>
                          )}
                        </td>
                      </tr>
                      {openRow ? (
                        <tr>
                          <td className={tdCls} colSpan={6}>
                            <div className="rounded-md border border-[#e6eaf0] bg-[#f7f9fc] p-3 text-[13px]">
                              <p className="font-medium text-[#1a1a1a]">What they tried</p>
                              <p className="mt-1 whitespace-pre-wrap text-[#3d4654]">
                                {ticket.what_tried}
                              </p>
                              {ticket.details ? (
                                <>
                                  <p className="mt-3 font-medium text-[#1a1a1a]">Details</p>
                                  <p className="mt-1 whitespace-pre-wrap text-[#3d4654]">
                                    {ticket.details}
                                  </p>
                                </>
                              ) : null}
                              {ticket.current_url ? (
                                <p className="mt-2 text-[12px] text-[#7a8494]">
                                  URL: {ticket.current_url}
                                </p>
                              ) : null}
                              {ticket.status === "resolved" && ticket.resolver_notes ? (
                                <p className="mt-2 text-[12px] text-[#5b6572]">
                                  Resolver notes: {ticket.resolver_notes}
                                </p>
                              ) : null}
                              {ticket.status !== "resolved" ? (
                                <div className="mt-3 flex flex-wrap items-end gap-2">
                                  <div className="min-w-[220px] flex-1">
                                    <label
                                      className="mb-1 block text-[11px] text-[#5b6572]"
                                      htmlFor={`notes-${ticket.id}`}
                                    >
                                      Resolver notes (optional)
                                    </label>
                                    <Input
                                      id={`notes-${ticket.id}`}
                                      value={notes}
                                      onChange={(e) => setNotes(e.target.value)}
                                      placeholder="What was fixed / reply summary"
                                    />
                                  </div>
                                  <Button
                                    type="button"
                                    size="sm"
                                    disabled={busyId === ticket.id}
                                    onClick={() => void resolve(ticket)}
                                  >
                                    {busyId === ticket.id ? "Saving…" : "Mark resolved"}
                                  </Button>
                                </div>
                              ) : null}
                            </div>
                          </td>
                        </tr>
                      ) : null}
                    </Fragment>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      )}

      {data ? (
        <Pager page={page} pageSize={PAGE_SIZE} total={data.total} onPage={setPage} />
      ) : null}
    </>
  );
}
