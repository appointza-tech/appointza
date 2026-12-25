import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import {
  Check,
  Loader2,
  Megaphone,
  RefreshCw,
  Send,
  Users,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { cn } from "@/lib/utils";
import { useAuth } from "@/contexts/AuthContext";
import { resolveOrganisationId } from "@/utils/organisationContext.util";
import { OrganisationCommunicationIntegrationService } from "@/services/organisationCommunicationIntegration.service";
import { WhatsAppTemplateService } from "@/services/whatsappTemplate.service";
import { WhatsAppCampaignService } from "@/services/whatsappCampaign.service";
import { EnquiryService } from "@/services/enquiry.service";
import type { Enquiry } from "@/models/enquiry.model";
import type { WhatsAppTemplateDto } from "@/models/whatsappTemplate.model";
import type {
  WhatsAppCampaignAudienceConfig,
  WhatsAppCampaignAudiencePreviewResult,
  WhatsAppCampaignDto,
  WhatsAppCampaignVariableMap,
} from "@/models/whatsappCampaign.model";
import { defaultCampaignFieldKeyForPlaceholder } from "@/models/whatsappCampaign.model";
import { collectPlaceholderIndexes } from "@/utils/whatsappTemplate.util";
<<<<<<< HEAD
import { parseTemplateMappingKeys } from "@/utils/whatsappTemplateParams.util";
=======
import { CrmWhatsAppDripSequencesSection } from "@/pages/organization/crm/CrmWhatsAppDripSequencesSection";
>>>>>>> 5b2033277ee66be042d6f6c4d95d77c2126236d0

const campaignsApi = new WhatsAppCampaignService();
const integrationsApi = new OrganisationCommunicationIntegrationService();
const templatesApi = new WhatsAppTemplateService();
const enquiryApi = new EnquiryService();

type SimpleGroup = "pick_people" | "all_leads" | "new_leads" | "customers";

const GROUPS: Array<{ id: SimpleGroup; title: string; blurb: string }> = [
  {
    id: "pick_people",
    title: "Pick people",
    blurb: "Tick the names you want",
  },
  {
    id: "all_leads",
    title: "All leads",
    blurb: "Everyone in CRM contacts",
  },
  {
    id: "new_leads",
    title: "New leads",
    blurb: "Only leads marked as New",
  },
  {
    id: "customers",
    title: "Customers",
    blurb: "People who booked with you",
  },
];

function apiError(err: unknown, fallback: string): string {
  return (
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ||
    (err instanceof Error ? err.message : fallback)
  );
}

function statusLabel(status: string): string {
  switch ((status || "").toLowerCase()) {
    case "queued":
    case "dispatching":
      return "Sending…";
    case "completed":
      return "Sent";
    case "completed_with_errors":
      return "Sent (some failed)";
    case "paused":
      return "Paused";
    case "cancelled":
      return "Stopped";
    case "failed":
      return "Failed";
    case "ready":
      return "Ready";
    case "scheduled":
      return "Scheduled";
    case "validating":
      return "Checking…";
    case "draft":
      return "Not sent";
    default:
      return status || "Not sent";
  }
}

function statusTone(status: string): string {
  switch ((status || "").toLowerCase()) {
    case "completed":
      return "bg-emerald-50 text-emerald-700";
    case "queued":
    case "dispatching":
    case "scheduled":
      return "bg-blue-50 text-blue-700";
    case "paused":
      return "bg-amber-50 text-amber-800";
    case "failed":
    case "cancelled":
      return "bg-red-50 text-red-700";
    default:
      return "bg-slate-100 text-slate-700";
  }
}

function audienceFromGroup(
  group: SimpleGroup,
  search: string,
  selectedLeadIds: number[],
  attestedConsent: boolean,
): WhatsAppCampaignAudienceConfig {
  if (group === "pick_people") {
    return {
      sources: ["lead"],
      enquiry_ids: selectedLeadIds,
      attested_marketing_consent: attestedConsent,
      limit: 5000,
    };
  }
  if (group === "customers") {
    return {
      sources: ["client"],
      search: search.trim(),
      attested_marketing_consent: attestedConsent,
      limit: 5000,
    };
  }
  if (group === "new_leads") {
    return {
      sources: ["lead"],
      lead_status: "new",
      search: search.trim(),
      attested_marketing_consent: attestedConsent,
      limit: 5000,
    };
  }
  return {
    sources: ["lead"],
    search: search.trim(),
    attested_marketing_consent: attestedConsent,
    limit: 5000,
  };
}

function exclusionLabel(reason: string): string {
  switch (reason) {
    case "missing_consent":
      return "Need your permission (no WhatsApp marketing consent yet)";
    case "opted_out":
      return "Asked to stop (opted out)";
    case "invalid_phone":
      return "Phone number missing or invalid";
    case "duplicate":
      return "Duplicate phone";
    default:
      return reason;
  }
}

function leadLabel(lead: Enquiry): string {
  return (
    lead.name ||
    lead.owner_name ||
    lead.business_name ||
    lead.mobile ||
    `Lead #${lead.id}`
  );
}

function buildDefaultMappings(
  template: WhatsAppTemplateDto | null,
  sources: string[],
): WhatsAppCampaignVariableMap[] {
  if (!template) return [];
  let body = template.content || "";
  try {
    const comps = JSON.parse(template.components_json || "[]") as Array<{
      type?: string;
      text?: string;
    }>;
    const bodyComp = comps.find((c) => (c.type || "").toUpperCase() === "BODY");
    if (bodyComp?.text) body = bodyComp.text;
  } catch {
    /* ignore */
  }
  const indexes = collectPlaceholderIndexes(body);
  const stored = parseTemplateMappingKeys(
    template.variable_mappings_json,
    indexes,
    template.category,
    body,
  );
  return indexes.map((n) => {
    const sourceKey = stored[n] || defaultCampaignFieldKeyForPlaceholder(n, sources);
    return {
      placeholder: `{{${n}}}`,
      source_type: "field",
      source_key: sourceKey,
      fixed_value: "",
      fallback_value:
        sourceKey === "city" || sourceKey === "area"
          ? "your area"
          : n === 1
            ? "there"
            : "your property",
      allow_empty: false,
    };
  });
}

/**
 * Simple WhatsApp send page: pick a group → pick a message → send.
 */
export default function CrmWhatsAppCampaigns() {
  const { user } = useAuth();
  const orgId = resolveOrganisationId(user?.organisationid);

  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [group, setGroup] = useState<SimpleGroup>("pick_people");
  const [search, setSearch] = useState("");
  const [peopleSearch, setPeopleSearch] = useState("");
  const [people, setPeople] = useState<Enquiry[]>([]);
  const [peopleLoading, setPeopleLoading] = useState(false);
  const [selectedLeadIds, setSelectedLeadIds] = useState<Set<number>>(() => new Set());
  const [templateId, setTemplateId] = useState(0);
  const [connectionId, setConnectionId] = useState(0);
  const [connections, setConnections] = useState<Array<{ id: number; label: string }>>([]);
  const [templates, setTemplates] = useState<WhatsAppTemplateDto[]>([]);
  const [preview, setPreview] = useState<WhatsAppCampaignAudiencePreviewResult | null>(null);
  const [list, setList] = useState<WhatsAppCampaignDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [successMsg, setSuccessMsg] = useState<string | null>(null);
  const [iHavePermission, setIHavePermission] = useState(false);

  const selectedTemplate = useMemo(
    () => templates.find((t) => t.id === templateId) ?? null,
    [templates, templateId],
  );

  const selectedIds = useMemo(() => [...selectedLeadIds], [selectedLeadIds]);

  const audience = useMemo(
    () => audienceFromGroup(group, search, selectedIds, iHavePermission),
    [group, search, selectedIds, iHavePermission],
  );

  const missingConsentCount = preview?.exclusion_reasons?.missing_consent ?? 0;

  const filteredPeople = useMemo(() => {
    const q = peopleSearch.trim().toLowerCase();
    const withPhone = people.filter((p) => (p.mobile || "").trim().length > 0);
    if (!q) return withPhone;
    return withPhone.filter((p) =>
      [p.name, p.owner_name, p.business_name, p.mobile, p.email]
        .filter(Boolean)
        .join(" ")
        .toLowerCase()
        .includes(q),
    );
  }, [people, peopleSearch]);

  const loadList = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      setList(await campaignsApi.select({ limit: 30 }));
    } catch {
      if (!silent) setList([]);
    } finally {
      if (!silent) setLoading(false);
    }
  }, []);

  const loadPeople = useCallback(async () => {
    if (!orgId) return;
    setPeopleLoading(true);
    try {
      const rows = await enquiryApi.selectByOrganisation(orgId);
      setPeople(Array.isArray(rows) ? rows : []);
    } catch {
      setPeople([]);
    } finally {
      setPeopleLoading(false);
    }
  }, [orgId]);

  const loadSetup = useCallback(async () => {
    if (!orgId) return;
    setError(null);
    try {
      const integrations = await integrationsApi.select({
        organisation_id: orgId,
        provider: "whatsapp",
      });
      const conns = integrations
        .filter((i) => i.provider === "whatsapp" && i.status === "connected" && i.whatsapp?.id)
        .map((i) => ({
          id: i.whatsapp!.id,
          label: i.whatsapp!.business_phone || i.connection_name || `WhatsApp ${i.whatsapp!.id}`,
        }));
      setConnections(conns);
      const active = conns[0]?.id || 0;
      setConnectionId(active);

      const approved = await templatesApi.select({ status: "approved", limit: 100 });
      const filtered = approved.filter(
        (t) => !active || !t.whatsapp_connection_id || t.whatsapp_connection_id === active,
      );
      setTemplates(filtered);
      if (filtered[0]?.id) setTemplateId(filtered[0].id);
    } catch (err) {
      setError(apiError(err, "Could not load WhatsApp. Connect WhatsApp in Profile first."));
    }
  }, [orgId]);

  useEffect(() => {
    void loadList();
    void loadSetup();
    void loadPeople();
  }, [loadList, loadSetup, loadPeople]);

  useEffect(() => {
    const active = list.some((c) =>
      ["queued", "dispatching", "validating", "ready"].includes((c.status || "").toLowerCase()),
    );
    if (!active) return;
    const timer = window.setInterval(() => {
      void loadList(true);
    }, 4000);
    return () => window.clearInterval(timer);
  }, [list, loadList]);

  const togglePerson = (id: number) => {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
    setPreview(null);
  };

  const selectAllVisible = () => {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      for (const p of filteredPeople) next.add(p.id);
      return next;
    });
    setPreview(null);
  };

  const clearSelection = () => {
    setSelectedLeadIds(new Set());
    setPreview(null);
  };

  const countPeople = async (opts?: { attestedConsent?: boolean }) => {
    if (connectionId <= 0) {
      setError("Connect WhatsApp first (Profile → WhatsApp).");
      return;
    }
    if (group === "pick_people" && selectedIds.length === 0) {
      setError("Tick at least one person first.");
      return;
    }
    const attested =
      typeof opts?.attestedConsent === "boolean" ? opts.attestedConsent : iHavePermission;
    const audienceForCount = audienceFromGroup(group, search, selectedIds, attested);
    setBusy(true);
    setError(null);
    try {
      const result = await campaignsApi.previewAudience({
        whatsapp_connection_id: connectionId,
        category: "marketing",
        audience: audienceForCount,
        sample_limit: 8,
      });
      setPreview(result);
      setStep(3);
    } catch (err) {
      setError(apiError(err, "Could not count people in this group."));
    } finally {
      setBusy(false);
    }
  };

  const sendNow = async () => {
    if (connectionId <= 0 || templateId <= 0) {
      setError("Pick a WhatsApp number and a message first.");
      return;
    }
    if (group === "pick_people" && selectedIds.length === 0) {
      setError("Tick at least one person first.");
      return;
    }
    const who =
      group === "pick_people"
        ? `${selectedIds.length} selected people`
        : GROUPS.find((g) => g.id === group)?.title || "group";
    if (!window.confirm(`Send this WhatsApp message to ${who} now?`)) return;

    setBusy(true);
    setError(null);
    setSuccessMsg(null);
    try {
      const groupTitle =
        group === "pick_people"
          ? `${selectedIds.length} people`
          : GROUPS.find((g) => g.id === group)?.title || "Group";
      const templateName = selectedTemplate?.template_name || "Message";
      const mappings = buildDefaultMappings(selectedTemplate, audience.sources || ["lead"]);

      const created = await campaignsApi.create({
        whatsapp_connection_id: connectionId,
        message_template_id: templateId,
        name: `${groupTitle} · ${templateName} · ${new Date().toLocaleString()}`,
        description: "Quick send from CRM",
        category: "marketing",
        audience,
        variable_mapping: mappings,
      });

      const validated = await campaignsApi.validate(created.id);
      if (!validated.is_valid || !validated.campaign) {
        setError(validated.errors?.join(" ") || "Not ready to send. Check the template and group.");
        await loadList();
        return;
      }

      await campaignsApi.send(validated.campaign.id, validated.campaign.version);
      setSuccessMsg(
        `Sending to about ${validated.audience?.eligible_count ?? preview?.eligible_count ?? 0} people. You can watch progress below.`,
      );
      setStep(1);
      setPreview(null);
      setIHavePermission(false);
      setSelectedLeadIds(new Set());
      await loadList();
    } catch (err) {
      setError(apiError(err, "Send failed. Nothing was marked as delivered."));
      await loadList();
    } finally {
      setBusy(false);
    }
  };

  const stopSend = async (c: WhatsAppCampaignDto) => {
    if (!window.confirm(`Stop "${c.name}"? Messages already sent cannot be taken back.`)) return;
    try {
      await campaignsApi.cancel(c.id, c.version);
      await loadList();
    } catch (err) {
      setError(apiError(err, "Could not stop."));
    }
  };

  return (
    <div className="flex h-full min-h-0 flex-col bg-[#f5f7f9]">
      <header className="shrink-0 border-b border-[#e6eaf0] bg-white px-4 py-4 sm:px-6">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h1 className="text-[20px] font-semibold text-[#1a1a1a]">Send WhatsApp</h1>
            <p className="mt-1 text-[13px] text-[#667085]">
              1) Pick people or a group · 2) Pick a message · 3) Send
            </p>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-8 gap-1.5"
            onClick={() => {
              void loadList();
              void loadSetup();
            }}
          >
            <RefreshCw className="h-3.5 w-3.5" />
            Refresh
          </Button>
        </div>
      </header>

      <div className="min-h-0 flex-1 overflow-y-auto px-4 py-5 sm:px-6">
        <div className="mx-auto max-w-2xl space-y-4">
          {error ? (
            <p className="rounded-lg bg-red-50 px-3 py-2 text-[13px] text-red-700" role="alert">
              {error}
            </p>
          ) : null}
          {successMsg ? (
            <p className="rounded-lg bg-emerald-50 px-3 py-2 text-[13px] text-emerald-800">
              {successMsg}
            </p>
          ) : null}

          {connections.length === 0 ? (
            <div className="rounded-xl border border-[#e6eaf0] bg-white p-5 text-center">
              <p className="text-[14px] font-medium text-[#1a1a1a]">WhatsApp is not connected</p>
              <p className="mt-1 text-[13px] text-[#667085]">
                Connect WhatsApp once, then you can send to groups here.
              </p>
              <Button asChild className="mt-3 h-9 bg-[#00a884] hover:bg-[#008f72]">
                <Link to="/organization/profile?tab=whatsapp">Connect WhatsApp</Link>
              </Button>
            </div>
          ) : (
            <>
              {/* Step 1 — Group */}
              <section
                className={cn(
                  "rounded-xl border bg-white p-4 sm:p-5",
                  step === 1 ? "border-[#2a5af5] shadow-sm" : "border-[#e6eaf0]",
                )}
              >
                <div className="mb-3 flex items-center gap-2">
                  <span className="flex h-7 w-7 items-center justify-center rounded-full bg-[#eef2ff] text-[13px] font-semibold text-[#2a5af5]">
                    1
                  </span>
                  <h2 className="text-[15px] font-semibold text-[#1a1a1a]">Who should get it?</h2>
                </div>
                <div className="grid gap-2 sm:grid-cols-2">
                  {GROUPS.map((g) => {
                    const on = group === g.id;
                    return (
                      <button
                        key={g.id}
                        type="button"
                        onClick={() => {
                          setGroup(g.id);
                          setPreview(null);
                          setStep(1);
                          if (g.id === "pick_people" && people.length === 0) void loadPeople();
                        }}
                        className={cn(
                          "rounded-lg border px-3 py-3 text-left transition",
                          on
                            ? "border-[#2a5af5] bg-[#eef2ff]"
                            : "border-[#e6eaf0] hover:bg-[#f8fafc]",
                        )}
                      >
                        <Users
                          className={cn("mb-2 h-5 w-5", on ? "text-[#2a5af5]" : "text-[#98a2b3]")}
                        />
                        <p className="text-[13px] font-semibold text-[#1a1a1a]">{g.title}</p>
                        <p className="mt-0.5 text-[12px] text-[#667085]">{g.blurb}</p>
                      </button>
                    );
                  })}
                </div>

                {group === "pick_people" ? (
                  <div className="mt-3 space-y-2">
                    <div className="flex flex-wrap items-center gap-2">
                      <Input
                        className="h-9 min-w-[12rem] flex-1"
                        value={peopleSearch}
                        onChange={(e) => setPeopleSearch(e.target.value)}
                        placeholder="Search name or phone…"
                      />
                      <Button
                        type="button"
                        variant="outline"
                        className="h-9"
                        onClick={selectAllVisible}
                        disabled={filteredPeople.length === 0}
                      >
                        Select all
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        className="h-9"
                        onClick={clearSelection}
                        disabled={selectedLeadIds.size === 0}
                      >
                        Clear
                      </Button>
                    </div>
                    <p className="text-[12px] font-medium text-[#344054]">
                      {selectedLeadIds.size} selected
                    </p>
                    {peopleLoading ? (
                      <p className="flex items-center gap-2 text-[13px] text-[#667085]">
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                        Loading people…
                      </p>
                    ) : filteredPeople.length === 0 ? (
                      <p className="rounded-lg bg-[#f8fafc] px-3 py-3 text-[13px] text-[#667085]">
                        No contacts with a phone number. Add leads under CRM → Contacts first.
                      </p>
                    ) : (
                      <div className="max-h-[28rem] space-y-1 overflow-y-auto rounded-lg border border-[#eef1f5] p-2">
                        {filteredPeople.map((p) => {
                          const on = selectedLeadIds.has(p.id);
                          return (
                            <label
                              key={p.id}
                              className={cn(
                                "flex cursor-pointer items-center gap-2.5 rounded-md px-2 py-2 text-[13px]",
                                on ? "bg-[#eef2ff]" : "hover:bg-[#f8fafc]",
                              )}
                            >
                              <input
                                type="checkbox"
                                className="h-4 w-4 accent-[#2a5af5]"
                                checked={on}
                                onChange={() => togglePerson(p.id)}
                              />
                              <span className="min-w-0 flex-1">
                                <span className="block font-medium text-[#1a1a1a]">
                                  {leadLabel(p)}
                                </span>
                                <span className="block text-[11px] text-[#8b95a5]">
                                  {p.mobile}
                                  {p.business_name ? ` · ${p.business_name}` : ""}
                                </span>
                              </span>
                            </label>
                          );
                        })}
                      </div>
                    )}
                  </div>
                ) : (
                  <div className="mt-3">
                    <Label htmlFor="group-search" className="text-[12px] text-[#667085]">
                      Optional: only names/phones that contain…
                    </Label>
                    <Input
                      id="group-search"
                      className="mt-1 h-9"
                      value={search}
                      onChange={(e) => {
                        setSearch(e.target.value);
                        setPreview(null);
                      }}
                      placeholder="e.g. Priya or 98765"
                    />
                  </div>
                )}

                <div className="mt-4 flex justify-end">
                  <Button
                    type="button"
                    className="h-9 bg-[#2a5af5] hover:bg-[#214ad1]"
                    disabled={group === "pick_people" && selectedLeadIds.size === 0}
                    onClick={() => {
                      if (group === "pick_people" && selectedLeadIds.size === 0) {
                        setError("Tick at least one person first.");
                        return;
                      }
                      setError(null);
                      setStep(2);
                    }}
                  >
                    Next: pick message
                    {group === "pick_people" && selectedLeadIds.size > 0
                      ? ` (${selectedLeadIds.size})`
                      : ""}
                  </Button>
                </div>
              </section>

              {/* Step 2 — Message */}
              <section
                className={cn(
                  "rounded-xl border bg-white p-4 sm:p-5",
                  step === 2 ? "border-[#2a5af5] shadow-sm" : "border-[#e6eaf0]",
                )}
              >
                <div className="mb-3 flex items-center gap-2">
                  <span className="flex h-7 w-7 items-center justify-center rounded-full bg-[#eef2ff] text-[13px] font-semibold text-[#2a5af5]">
                    2
                  </span>
                  <h2 className="text-[15px] font-semibold text-[#1a1a1a]">Which message?</h2>
                </div>
                {templates.length === 0 ? (
                  <div className="rounded-lg bg-[#fff8e6] px-3 py-2 text-[13px] text-[#7a5b00]">
                    No approved messages yet.{" "}
                    <Link
                      to="/organization/crm/templates"
                      className="font-medium text-[#2a5af5] underline"
                    >
                      Create a template
                    </Link>{" "}
                    and wait for WhatsApp to approve it.
                  </div>
                ) : (
                  <div className="max-h-56 space-y-2 overflow-y-auto">
                    {templates.map((t) => {
                      const on = templateId === t.id;
                      return (
                        <button
                          key={t.id}
                          type="button"
                          onClick={() => {
                            setTemplateId(t.id);
                            setStep(2);
                          }}
                          className={cn(
                            "flex w-full items-start gap-2 rounded-lg border px-3 py-2.5 text-left",
                            on
                              ? "border-[#2a5af5] bg-[#eef2ff]"
                              : "border-[#e6eaf0] hover:bg-[#f8fafc]",
                          )}
                        >
                          <span
                            className={cn(
                              "mt-0.5 flex h-5 w-5 shrink-0 items-center justify-center rounded-full border",
                              on
                                ? "border-[#2a5af5] bg-[#2a5af5] text-white"
                                : "border-[#d0d5dd]",
                            )}
                          >
                            {on ? <Check className="h-3 w-3" /> : null}
                          </span>
                          <span>
                            <span className="block text-[13px] font-medium text-[#1a1a1a]">
                              {t.template_name}
                            </span>
                            <span className="block text-[11px] text-[#8b95a5]">
                              {t.language_code} · approved
                            </span>
                          </span>
                        </button>
                      );
                    })}
                  </div>
                )}
                <div className="mt-4 flex flex-wrap justify-between gap-2">
                  <Button type="button" variant="outline" className="h-9" onClick={() => setStep(1)}>
                    Back
                  </Button>
                  <Button
                    type="button"
                    className="h-9 bg-[#2a5af5] hover:bg-[#214ad1]"
                    disabled={!templateId || busy}
                    onClick={() => void countPeople()}
                  >
                    {busy ? (
                      <>
                        <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" />
                        Counting…
                      </>
                    ) : (
                      "Next: review & send"
                    )}
                  </Button>
                </div>
              </section>

              {/* Step 3 — Send */}
              <section
                className={cn(
                  "rounded-xl border bg-white p-4 sm:p-5",
                  step === 3 ? "border-[#2a5af5] shadow-sm" : "border-[#e6eaf0]",
                )}
              >
                <div className="mb-3 flex items-center gap-2">
                  <span className="flex h-7 w-7 items-center justify-center rounded-full bg-[#eef2ff] text-[13px] font-semibold text-[#2a5af5]">
                    3
                  </span>
                  <h2 className="text-[15px] font-semibold text-[#1a1a1a]">Review & send</h2>
                </div>

                {step === 3 && preview ? (
                  <div className="space-y-3">
                    <div className="rounded-lg bg-[#f8fafc] px-3 py-3 text-[13px] text-[#344054]">
                      <p>
                        Group:{" "}
                        <strong>
                          {group === "pick_people"
                            ? `${selectedLeadIds.size} people you picked`
                            : GROUPS.find((g) => g.id === group)?.title}
                        </strong>
                        {group !== "pick_people" && search.trim()
                          ? ` (filter: “${search.trim()}”)`
                          : ""}
                      </p>
                      <p className="mt-1">
                        Message: <strong>{selectedTemplate?.template_name || "—"}</strong>
                      </p>
                      <p className="mt-2 text-[18px] font-semibold text-[#1a1a1a]">
                        {preview.eligible_count}{" "}
                        <span className="text-[13px] font-medium text-[#667085]">
                          people can get this
                        </span>
                      </p>
                      {preview.excluded_count > 0 ? (
                        <div className="mt-2 space-y-1 text-[12px] text-[#667085]">
                          <p>{preview.excluded_count} skipped right now:</p>
                          {Object.entries(preview.exclusion_reasons || {}).map(([reason, count]) => (
                            <p key={reason}>
                              · {count} — {exclusionLabel(reason)}
                            </p>
                          ))}
                        </div>
                      ) : null}
                    </div>

                    {missingConsentCount > 0 || preview.eligible_count === 0 || iHavePermission ? (
                      <label className="flex cursor-pointer items-start gap-2.5 rounded-lg border border-[#f0c36d] bg-[#fff8e6] px-3 py-3 text-[13px] text-[#5c4b1f]">
                        <input
                          type="checkbox"
                          className="mt-0.5 h-4 w-4 accent-[#2a5af5]"
                          checked={iHavePermission}
                          disabled={busy}
                          onChange={(e) => {
                            const next = e.target.checked;
                            setIHavePermission(next);
                            void countPeople({ attestedConsent: next });
                          }}
                        />
                        <span>
                          <strong>I have permission</strong> to WhatsApp these people.
                          {missingConsentCount > 0
                            ? ` (${missingConsentCount} blocked until you tick this)`
                            : ""}
                          <span className="mt-1 block text-[12px]">
                            Tick to unlock Send for people who have a phone but no stored consent yet.
                            People who opted out stay skipped.
                          </span>
                        </span>
                      </label>
                    ) : null}

                    {preview.samples?.length ? (
                      <div>
                        <p className="mb-1 text-[12px] font-medium text-[#667085]">Examples</p>
                        <ul className="space-y-1 text-[13px] text-[#344054]">
                          {preview.samples.slice(0, 5).map((s, i) => (
                            <li key={`${s.phone_normalized}-${i}`}>
                              {s.display_name || "Contact"} · {s.phone_normalized}
                            </li>
                          ))}
                        </ul>
                      </div>
                    ) : null}

                    <div className="flex flex-wrap justify-between gap-2 pt-1">
                      <Button
                        type="button"
                        variant="outline"
                        className="h-9"
                        onClick={() => setStep(2)}
                        disabled={busy}
                      >
                        Back
                      </Button>
                      <div className="flex flex-wrap gap-2">
                        {(preview.eligible_count <= 0 || iHavePermission) && (
                          <Button
                            type="button"
                            variant="outline"
                            className="h-10"
                            disabled={busy}
                            onClick={() => void countPeople()}
                          >
                            {busy ? (
                              <>
                                <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" />
                                Counting…
                              </>
                            ) : (
                              "Count again"
                            )}
                          </Button>
                        )}
                        <Button
                          type="button"
                          className="h-10 gap-2 bg-[#00a884] px-5 text-[14px] hover:bg-[#008f72]"
                          disabled={busy || preview.eligible_count <= 0}
                          onClick={() => void sendNow()}
                        >
                          {busy ? (
                            <>
                              <Loader2 className="h-4 w-4 animate-spin" />
                              Sending…
                            </>
                          ) : (
                            <>
                              <Send className="h-4 w-4" />
                              Send now
                            </>
                          )}
                        </Button>
                      </div>
                    </div>
                  </div>
                ) : (
                  <p className="text-[13px] text-[#667085]">
                    Finish steps 1 and 2, then click <strong>Next: review & send</strong>.
                  </p>
                )}
              </section>
            </>
          )}

          {/* Past sends */}
          <section className="pt-2">
            <h2 className="mb-2 text-[14px] font-semibold text-[#1a1a1a]">Recent sends</h2>
            {loading ? (
              <p className="flex items-center gap-2 text-[13px] text-[#667085]">
                <Loader2 className="h-3.5 w-3.5 animate-spin" />
                Loading…
              </p>
            ) : list.length === 0 ? (
              <div className="rounded-xl border border-dashed border-[#e6eaf0] bg-white px-4 py-8 text-center">
                <Megaphone className="mx-auto h-8 w-8 text-[#d0d5dd]" />
                <p className="mt-2 text-[13px] text-[#667085]">No sends yet. Make a group and send above.</p>
              </div>
            ) : (
              <div className="space-y-2">
                {list.map((c) => (
                  <div
                    key={c.id}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-[#e6eaf0] bg-white px-3 py-2.5"
                  >
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="truncate text-[13px] font-medium text-[#1a1a1a]">{c.name}</p>
                        <span
                          className={cn(
                            "rounded px-1.5 py-0.5 text-[10px] font-medium",
                            statusTone(c.status),
                          )}
                        >
                          {statusLabel(c.status)}
                        </span>
                      </div>
                      <p className="mt-0.5 text-[12px] text-[#667085]">
                        {c.eligible_count} people
                        {(c.accepted_count ?? 0) > 0
                          ? ` · ${c.accepted_count} accepted`
                          : ""}
                        {(c.failed_count ?? 0) > 0 ? ` · ${c.failed_count} failed` : ""}
                      </p>
                      {c.validation_summary ? (
                        <p className="mt-0.5 text-[12px] text-[#667085]">{c.validation_summary}</p>
                      ) : ["draft", "validating"].includes((c.status || "").toLowerCase()) ? (
                        <p className="mt-0.5 text-[12px] text-[#b45309]">
                          This send did not finish. Pick the people again and send.
                        </p>
                      ) : null}
                    </div>
                    {["queued", "dispatching", "paused", "ready", "scheduled"].includes(
                      (c.status || "").toLowerCase(),
                    ) ? (
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        className="h-7 text-[12px]"
                        onClick={() => void stopSend(c)}
                      >
                        Stop
                      </Button>
                    ) : null}
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>
      </div>
      <CrmWhatsAppDripSequencesSection />
    </div>
  );
}
