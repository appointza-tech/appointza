import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link } from "react-router-dom";
import {
  ArrowLeft,
  ArrowRight,
  Check,
  Loader2,
  Megaphone,
  MessageCircle,
  RefreshCw,
  Search,
  Send,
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
import type { WhatsAppTemplateComponent, WhatsAppTemplateDto } from "@/models/whatsappTemplate.model";
import type {
  WhatsAppCampaignAudienceConfig,
  WhatsAppCampaignAudiencePreviewResult,
  WhatsAppCampaignDto,
  WhatsAppCampaignRecipientDto,
  WhatsAppCampaignVariableMap,
} from "@/models/whatsappCampaign.model";
import { CAMPAIGN_FIELD_OPTIONS, defaultCampaignFieldKeyForPlaceholder } from "@/models/whatsappCampaign.model";
import { collectPlaceholderIndexes } from "@/utils/whatsappTemplate.util";
import { extractTemplateBodyText, parseTemplateMappingKeys, phoneDigitsMatch } from "@/utils/whatsappTemplateParams.util";
import { CrmWhatsAppDripSequencesSection } from "@/pages/organization/crm/CrmWhatsAppDripSequencesSection";

const campaignsApi = new WhatsAppCampaignService();
const integrationsApi = new OrganisationCommunicationIntegrationService();
const templatesApi = new WhatsAppTemplateService();
const enquiryApi = new EnquiryService();

type SimpleGroup = "pick_people" | "all_leads" | "new_leads" | "customers";

const GROUPS: Array<{ id: SimpleGroup; title: string; blurb: string }> = [
  {
    id: "pick_people",
    title: "Choose specific people",
    blurb: "Select individual leads from your contacts",
  },
  {
    id: "all_leads",
    title: "All leads",
    blurb: "Every lead in your CRM",
  },
  {
    id: "new_leads",
    title: "New leads",
    blurb: "Leads with the status New",
  },
  {
    id: "customers",
    title: "Customers",
    blurb: "Existing customers",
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
      return "WhatsApp permission has not been recorded";
    case "opted_out":
      return "Opted out of WhatsApp messages";
    case "invalid_phone":
      return "Phone number missing or invalid";
    case "duplicate":
      return "Same phone number as another contact";
    default:
      return readableName(reason);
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
  let header = "";
  let body = template.content || "";
  try {
    const comps = JSON.parse(template.components_json || "[]") as Array<{
      type?: string;
      text?: string;
    }>;
    const headerComp = comps.find((c) => (c.type || "").toUpperCase() === "HEADER");
    if (headerComp?.text) header = headerComp.text;
    const bodyComp = comps.find((c) => (c.type || "").toUpperCase() === "BODY");
    if (bodyComp?.text) body = bodyComp.text;
  } catch {
    /* ignore */
  }
  const indexes = collectPlaceholderIndexes(`${header}\n${body}`);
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

function readableName(value: string): string {
  const text = (value || "").replace(/[_-]+/g, " ").trim();
  return text ? text.charAt(0).toUpperCase() + text.slice(1) : "";
}

function peopleCount(count: number): string {
  return `${count} ${count === 1 ? "person" : "people"}`;
}

function fieldLabel(key: string): string {
  switch (key) {
    case "lead_name":
    case "customer_name":
      return "Contact name";
    case "organisation_name":
      return "Your organization name";
    case "business_name":
      return "Business name";
    case "owner_name":
      return "Owner name";
    case "phone":
      return "Phone number";
    default:
      return CAMPAIGN_FIELD_OPTIONS.find((o) => o.key === key)?.label || readableName(key);
  }
}

function templateComponents(template: WhatsAppTemplateDto | null): WhatsAppTemplateComponent[] {
  try {
    const parsed = JSON.parse(template?.components_json || "[]");
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

function languageLabel(code: string): string {
  try {
    return new Intl.DisplayNames(["en"], { type: "language" }).of(code.replace(/_/g, "-")) || code;
  } catch {
    return code;
  }
}

function formatDate(value?: string | null): string {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return date.toLocaleString([], { day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" });
}

function campaignTitle(c: WhatsAppCampaignDto): string {
  const parts = (c.name || "").split(" · ");
  if (parts.length >= 3) return readableName(parts.slice(1, -1).join(" · "));
  return readableName(c.template_name || c.name || "WhatsApp campaign");
}

function campaignAudience(c: WhatsAppCampaignDto): string {
  const parts = (c.name || "").split(" · ");
  return parts.length >= 3 ? parts[0] : "";
}

function hasSavedMappings(template: WhatsAppTemplateDto | null): boolean {
  try {
    const rows = JSON.parse(template?.variable_mappings_json || "[]");
    return Array.isArray(rows) && rows.length > 0;
  } catch {
    return false;
  }
}

function leadPreviewFields(lead: Enquiry): Record<string, string> {
  const display = lead.owner_name || lead.name || lead.business_name || "";
  return {
    lead_name: lead.name || display,
    customer_name: display,
    owner_name: lead.owner_name || "",
    business_name: lead.business_name || "",
    city: lead.city || "",
    area: lead.area || "",
    category: lead.category || "",
    website: lead.website || "",
    phone: (lead.mobile || "").replace(/\D/g, ""),
  };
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
  const [view, setView] = useState<"new" | "history" | "followups">("new");
  const [followupsOpened, setFollowupsOpened] = useState(false);
  const [setupLoading, setSetupLoading] = useState(true);
  const [setupFailed, setSetupFailed] = useState(false);
  const [templateSearch, setTemplateSearch] = useState("");
  const [previewPersonId, setPreviewPersonId] = useState(0);
  const [historyFilter, setHistoryFilter] = useState<"all" | "active" | "sent" | "issues">("all");
  const [historySearch, setHistorySearch] = useState("");
  const [visiblePeople, setVisiblePeople] = useState(100);
  const [peopleError, setPeopleError] = useState(false);
  const [listError, setListError] = useState(false);
  const scrollRef = useRef<HTMLDivElement>(null);
  const sendingRef = useRef(false);
  const preferredConnection = useRef(0);

  const selectedTemplate = useMemo(
    () => templates.find((t) => t.id === templateId) ?? null,
    [templates, templateId],
  );

  const campaignCategory = useMemo(
    () =>
      (selectedTemplate?.category || "").trim().toLowerCase() === "utility"
        ? "utility"
        : "marketing",
    [selectedTemplate?.category],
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
      setListError(false);
    } catch {
      if (!silent) setListError(true);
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
      setPeopleError(false);
    } catch {
      setPeople([]);
      setPeopleError(true);
    } finally {
      setPeopleLoading(false);
    }
  }, [orgId]);

  const loadSetup = useCallback(async () => {
    if (!orgId) {
      setSetupLoading(false);
      return;
    }
    setSetupLoading(true);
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
      const active =
        conns.find((c) => c.id === preferredConnection.current)?.id || conns[0]?.id || 0;
      preferredConnection.current = active;
      setConnectionId(active);

      const approved = await templatesApi.select({ status: "approved", limit: 100 });
      const filtered = approved.filter(
        (t) => !active || !t.whatsapp_connection_id || t.whatsapp_connection_id === active,
      );
      setTemplates(filtered);
      setTemplateId((prev) =>
        filtered.some((t) => t.id === prev) ? prev : filtered[0]?.id || 0,
      );
      setPreview(null);
      setStep((prev) => (prev === 3 ? 2 : prev));
      setSetupFailed(false);
    } catch (err) {
      setSetupFailed(true);
      setError(apiError(err, "Could not load WhatsApp. Try refreshing the page."));
    } finally {
      setSetupLoading(false);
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

  const changeConnection = async (id: number) => {
    preferredConnection.current = id;
    setConnectionId(id);
    setPreview(null);
    setIHavePermission(false);
    setStep(1);
    await loadSetup();
  };

  const togglePerson = (id: number) => {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
    setPreview(null);
    setIHavePermission(false);
  };

  const selectAllVisible = () => {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      for (const p of filteredPeople) next.add(p.id);
      return next;
    });
    setPreview(null);
    setIHavePermission(false);
  };

  const clearSelection = () => {
    setSelectedLeadIds(new Set());
    setPreview(null);
    setIHavePermission(false);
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
        category: campaignCategory,
        audience: audienceForCount,
        sample_limit: 8,
      });
      setPreview(result);
      setStep(3);
    } catch (err) {
      setPreview(null);
      setError(apiError(err, "Could not check the recipients. Please try again."));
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
    if (!preview || preview.eligible_count <= 0 || busy || sendingRef.current) return;
    const who = peopleCount(preview.eligible_count);
    if (
      !window.confirm(
        `Send "${readableName(selectedTemplate?.template_name || "Message")}" to ${who} on WhatsApp now?`,
      )
    )
      return;

    sendingRef.current = true;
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
        category: campaignCategory,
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
        `Your message to ${peopleCount(validated.audience?.eligible_count ?? preview?.eligible_count ?? 0)} is being sent. Track its progress here.`,
      );
      setStep(1);
      setView("history");
      setHistoryFilter("all");
      setHistorySearch("");
      setPreviewPersonId(0);
      setPreview(null);
      setIHavePermission(false);
      setSelectedLeadIds(new Set());
      await loadList();
    } catch (err) {
      setError(apiError(err, "Send failed. Nothing was marked as delivered."));
      await loadList();
    } finally {
      sendingRef.current = false;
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

  const hasRecipients = group !== "pick_people" || selectedLeadIds.size > 0;
  const selectedPeople = useMemo(
    () => people.filter((p) => selectedLeadIds.has(p.id)),
    [people, selectedLeadIds],
  );
  const audienceTitle =
    group === "pick_people"
      ? selectedLeadIds.size > 0
        ? `${peopleCount(selectedLeadIds.size)} selected`
        : "Choose recipients"
      : GROUPS.find((g) => g.id === group)?.title || "";
  const activeConnection = connections.find((c) => c.id === connectionId);

  const filteredTemplates = useMemo(() => {
    const q = templateSearch.trim().toLowerCase();
    if (!q) return templates;
    return templates.filter((t) =>
      `${t.template_name} ${readableName(t.template_name)} ${extractTemplateBodyText(t.components_json, t.content)}`
        .toLowerCase()
        .includes(q),
    );
  }, [templates, templateSearch]);

  const previewCandidates = useMemo(() => {
    if (step === 3 && preview) {
      const matched: Enquiry[] = [];
      for (const sample of preview.samples || []) {
        if (sample.eligibility_status !== "eligible" || sample.source_type === "client") continue;
        const pool = group === "pick_people" ? selectedPeople : people;
        const lead = pool.find((p) => phoneDigitsMatch(p.mobile, sample.phone_normalized));
        if (lead && !matched.some((m) => m.id === lead.id)) matched.push(lead);
      }
      if (matched.length > 0) return matched;
    }
    return group === "pick_people" ? selectedPeople : [];
  }, [step, preview, group, selectedPeople, people]);

  const previewPerson =
    previewCandidates.find((p) => p.id === previewPersonId) || previewCandidates[0] || null;

  const mappings = useMemo(
    () => buildDefaultMappings(selectedTemplate, audience.sources || ["lead"]),
    [selectedTemplate, audience.sources],
  );

  const messageParts = useMemo(() => {
    const components = templateComponents(selectedTemplate);
    const find = (type: string) =>
      components.find((c) => (c?.type || "").toUpperCase() === type);
    return {
      body: selectedTemplate
        ? extractTemplateBodyText(selectedTemplate.components_json, selectedTemplate.content)
        : "",
      header: find("HEADER"),
      footer: find("FOOTER")?.text || "",
      buttons: find("BUTTONS")?.buttons || [],
    };
  }, [selectedTemplate]);

  const previewValues = useMemo(() => {
    const fields = previewPerson ? leadPreviewFields(previewPerson) : null;
    const saved = hasSavedMappings(selectedTemplate);
    const values: Record<number, string> = {};
    for (const m of mappings) {
      const n = Number(m.placeholder.replace(/\D/g, ""));
      const value = fields?.[m.source_key]?.trim();
      if (value) {
        values[n] = value;
      } else if (
        fields &&
        !["organisation_name", "booking_datetime", "service_name", "event_name", "booking_reference"].includes(
          m.source_key,
        )
      ) {
        values[n] = saved ? (n === 1 ? "there" : "your property") : m.fallback_value || fieldLabel(m.source_key);
      } else {
        values[n] = `[${fieldLabel(m.source_key)}]`;
      }
    }
    return values;
  }, [mappings, previewPerson, selectedTemplate]);

  const renderPreviewText = (text: string) =>
    (text || "").split(/(\{\{\d+\}\})/g).map((part, i) => {
      const match = part.match(/^\{\{(\d+)\}\}$/);
      if (!match) return <span key={i}>{part}</span>;
      const n = Number(match[1]);
      return (
        <span key={i} className="rounded bg-[#d9fdd3] px-0.5 font-medium">
          {previewValues[n] || `[Detail ${n}]`}
        </span>
      );
    });

  const filteredHistory = useMemo(() => {
    const q = historySearch.trim().toLowerCase();
    return list.filter((c) => {
      const status = (c.status || "").toLowerCase();
      if (
        historyFilter === "active" &&
        !["queued", "dispatching", "scheduled", "paused", "validating", "cancelling"].includes(status)
      )
        return false;
      if (historyFilter === "sent" && !["completed", "completed_with_errors"].includes(status))
        return false;
      if (
        historyFilter === "issues" &&
        !["failed", "draft", "completed_with_errors", "cancelled", "ready"].includes(status)
      )
        return false;
      return !q || `${c.name} ${readableName(c.name)} ${c.template_name || ""}`.toLowerCase().includes(q);
    });
  }, [list, historyFilter, historySearch]);

  useEffect(() => {
    if (scrollRef.current) scrollRef.current.scrollTop = 0;
  }, [step, view]);

  const goToStep = (next: 1 | 2 | 3) => {
    if (busy || setupLoading) return;
    setError(null);
    if (next === 1) {
      setStep(1);
      return;
    }
    if (!hasRecipients) {
      setError("Select at least one person to continue.");
      setStep(1);
      return;
    }
    if (next === 2) {
      setStep(2);
      return;
    }
    if (!templateId) {
      setError("Choose a message to continue.");
      setStep(2);
      return;
    }
    void countPeople();
  };

  const openView = (next: "new" | "history" | "followups") => {
    setView(next);
    if (next !== view) setSuccessMsg(null);
    if (next === "followups") setFollowupsOpened(true);
    if (next === "history") void loadList(true);
  };

  const [wideLayout, setWideLayout] = useState(false);
  useEffect(() => {
    const el = scrollRef.current;
    if (!el) return;
    const observer = new ResizeObserver(() => setWideLayout(el.clientWidth >= 820));
    observer.observe(el);
    return () => observer.disconnect();
  }, []);

  const locked = busy || setupLoading;

  return (
    <div className="flex h-full min-h-0 flex-col bg-[#f5f7f9]">
      <header className="shrink-0 border-b border-[#e6eaf0] bg-white px-4 pt-3 sm:px-6 sm:pt-4">
        <div className="mx-auto max-w-6xl">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <h1 className="text-[20px] font-semibold text-[#1a1a1a]">Send WhatsApp</h1>
              <p className="mt-1 hidden text-[13px] text-[#667085] sm:block">
                Send one message to several people and track delivery.
              </p>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              {connections.length > 1 ? (
                <label className="flex items-center gap-2 text-[12px] text-[#667085]">
                  Send from
                  <select
                    className="h-9 max-w-[12rem] rounded-lg border border-[#e6eaf0] bg-white px-2 text-[13px] text-[#1a1a1a]"
                    value={connectionId}
                    disabled={locked}
                    onChange={(e) => void changeConnection(Number(e.target.value))}
                  >
                    {connections.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.label}
                      </option>
                    ))}
                  </select>
                </label>
              ) : activeConnection ? (
                <span className="inline-flex items-center gap-2 rounded-full bg-emerald-50 px-3 py-1.5 text-[12px] font-medium text-emerald-800">
                  <span className="h-2 w-2 rounded-full bg-emerald-500" />
                  Sending from {activeConnection.label}
                </span>
              ) : null}
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="h-9 gap-1.5"
                disabled={locked}
                onClick={() => {
                  void loadList();
                  void loadSetup();
                  void loadPeople();
                }}
              >
                <RefreshCw className={cn("h-3.5 w-3.5", setupLoading && "animate-spin")} />
                Refresh
              </Button>
            </div>
          </div>

          <nav aria-label="WhatsApp campaigns" className="mt-3 flex justify-between gap-1 overflow-x-auto sm:mt-4 sm:justify-start sm:gap-4">
            {(
              [
                { id: "new", label: "New message" },
                { id: "history", label: "Message history" },
                { id: "followups", label: "Automatic follow-ups" },
              ] as const
            ).map((tab) => (
              <button
                key={tab.id}
                type="button"
                aria-current={view === tab.id ? "page" : undefined}
                onClick={() => openView(tab.id)}
                className={cn(
                  "flex shrink-0 items-center gap-1.5 whitespace-nowrap border-b-2 px-1 py-3 text-[12px] font-medium transition sm:gap-2 sm:px-2 sm:text-[13px]",
                  view === tab.id
                    ? "border-[#2a5af5] text-[#2a5af5]"
                    : "border-transparent text-[#667085] hover:text-[#1a1a1a]",
                )}
              >
                {tab.label}
                {tab.id === "history" && list.length > 0 ? (
                  <span className="rounded-full bg-[#f2f4f7] px-1.5 py-0.5 text-[11px] text-[#475467]">
                    {list.length}
                  </span>
                ) : null}
              </button>
            ))}
          </nav>
        </div>
      </header>

      <div ref={scrollRef} className="min-h-0 flex-1 overflow-y-auto px-4 py-5 sm:px-6">
        <div className="mx-auto max-w-6xl space-y-4">
          {error ? (
            <div className="flex items-start justify-between gap-3 rounded-lg border border-red-100 bg-red-50 px-4 py-3 text-[13px] text-red-700" role="alert">
              <p>{error}</p>
              <button type="button" className="shrink-0 font-medium underline" onClick={() => setError(null)}>
                Dismiss
              </button>
            </div>
          ) : null}
          {successMsg ? (
            <div className="flex items-start justify-between gap-3 rounded-lg border border-emerald-100 bg-emerald-50 px-4 py-3 text-[13px] text-emerald-800" role="status">
              <p>{successMsg}</p>
              <button type="button" className="shrink-0 font-medium underline" onClick={() => setSuccessMsg(null)}>
                Dismiss
              </button>
            </div>
          ) : null}

          {view === "new" && (
            <>
              {connections.length === 0 ? (
                <div className="rounded-xl border border-[#e6eaf0] bg-white p-8 text-center">
                  {setupLoading ? (
                    <p className="flex items-center justify-center gap-2 text-[13px] text-[#667085]">
                      <Loader2 className="h-4 w-4 animate-spin" />
                      Loading WhatsApp…
                    </p>
                  ) : setupFailed ? (
                    <>
                      <p className="text-[15px] font-semibold text-[#1a1a1a]">Could not load WhatsApp</p>
                      <Button type="button" variant="outline" className="mt-3" onClick={() => void loadSetup()}>
                        Try again
                      </Button>
                    </>
                  ) : (
                    <>
                      <MessageCircle className="mx-auto mb-3 h-8 w-8 text-[#00a884]" />
                      <p className="text-[15px] font-semibold text-[#1a1a1a]">Connect your WhatsApp account</p>
                      <p className="mt-1 text-[13px] text-[#667085]">
                        Connect a WhatsApp business number to start sending messages.
                      </p>
                      <Button asChild className="mt-4 h-9 bg-[#008f72] text-white hover:bg-[#007a61]">
                        <Link to="/organization/crm/whatsapp/settings">Connect WhatsApp</Link>
                      </Button>
                    </>
                  )}
                </div>
              ) : (
                <>
                  <ol aria-label="Message steps" className="grid grid-cols-3 gap-2 rounded-xl border border-[#e6eaf0] bg-white p-2">
                    {[
                      { n: 1 as const, title: "Recipients", detail: audienceTitle },
                      {
                        n: 2 as const,
                        title: "Message",
                        detail: selectedTemplate ? readableName(selectedTemplate.template_name) : "Choose a message",
                      },
                      { n: 3 as const, title: "Review & send", detail: "Check before sending" },
                    ].map((item) => (
                      <li key={item.n} className="min-w-0">
                        <button
                          type="button"
                          aria-current={step === item.n ? "step" : undefined}
                          disabled={
                            locked ||
                            (item.n > 1 && !hasRecipients) ||
                            (item.n === 3 && !templateId)
                          }
                          onClick={() => {
                            if (item.n !== step) goToStep(item.n);
                          }}
                          className={cn(
                            "flex h-full w-full flex-col items-center gap-1 rounded-lg px-1 py-2 text-center transition disabled:cursor-default sm:flex-row sm:gap-3 sm:px-3 sm:text-left",
                            step === item.n ? "bg-[#eef2ff]" : "enabled:hover:bg-[#f8fafc]",
                          )}
                        >
                          <span
                            className={cn(
                              "flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-[12px] font-semibold",
                              step === item.n
                                ? "bg-[#2a5af5] text-white"
                                : step > item.n
                                  ? "bg-emerald-100 text-emerald-700"
                                  : "bg-[#f2f4f7] text-[#667085]",
                            )}
                          >
                            {step > item.n ? <Check className="h-4 w-4" /> : item.n}
                          </span>
                          <span className="min-w-0">
                            <span className={cn("block text-[12px] font-semibold sm:text-[13px]", step === item.n ? "text-[#2a5af5]" : "text-[#344054]")}>
                              {item.title}
                            </span>
                            <span className="hidden truncate text-[11px] text-[#667085] sm:block">{item.detail}</span>
                          </span>
                        </button>
                      </li>
                    ))}
                  </ol>

                  <div className={cn("grid items-start gap-4", wideLayout && "grid-cols-[minmax(0,1fr)_300px] 2xl:grid-cols-[minmax(0,1fr)_340px]")}>
                    <fieldset disabled={locked} className="min-w-0 rounded-xl border border-[#e6eaf0] bg-white p-4 sm:p-5">
                      {step === 1 && (
                        <section aria-labelledby="campaign-recipients">
                          <h2 id="campaign-recipients" className="text-[17px] font-semibold text-[#1a1a1a]">
                            Who should receive this message?
                          </h2>
                          <p className="mb-4 mt-1 text-[13px] text-[#667085]">
                            Choose individual people or send to a group.
                          </p>
                          <div className="grid grid-cols-2 gap-2">
                            {GROUPS.map((g) => {
                              const on = group === g.id;
                              return (
                                <button
                                  key={g.id}
                                  type="button"
                                  aria-pressed={on}
                                  onClick={() => {
                                    if (group !== g.id) {
                                      setGroup(g.id);
                                      setPreview(null);
                                      setIHavePermission(false);
                                      setPreviewPersonId(0);
                                    }
                                    setError(null);
                                    if (g.id === "pick_people" && people.length === 0) void loadPeople();
                                  }}
                                  className={cn(
                                    "flex items-start gap-2.5 rounded-lg border px-3 py-3 text-left transition",
                                    on ? "border-[#2a5af5] bg-[#eef2ff]" : "border-[#e6eaf0] hover:bg-[#f8fafc]",
                                  )}
                                >
                                  <span className={cn("mt-0.5 flex h-4 w-4 shrink-0 items-center justify-center rounded-full border", on ? "border-[#2a5af5]" : "border-[#98a2b3]")}>
                                    {on ? <span className="h-2 w-2 rounded-full bg-[#2a5af5]" /> : null}
                                  </span>
                                  <span>
                                    <span className="block text-[13px] font-semibold text-[#1a1a1a]">{g.title}</span>
                                    <span className="mt-0.5 block text-[12px] text-[#667085]">{g.blurb}</span>
                                  </span>
                                </button>
                              );
                            })}
                          </div>

                          {group === "pick_people" ? (
                            <div className="mt-5">
                              <div className="relative">
                                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[#98a2b3]" />
                                <Input
                                  aria-label="Search contacts"
                                  className="h-10 pl-9"
                                  value={peopleSearch}
                                  onChange={(e) => {
                                    setPeopleSearch(e.target.value);
                                    setVisiblePeople(100);
                                  }}
                                  placeholder="Search by name, business, or phone"
                                />
                              </div>
                              <div className="mt-3 overflow-hidden rounded-lg border border-[#e6eaf0]">
                                <div className="flex flex-wrap items-center justify-between gap-2 border-b border-[#e6eaf0] bg-[#f8fafc] px-3 py-2">
                                  <p className="text-[12px] font-medium text-[#344054]" aria-live="polite">
                                    {selectedLeadIds.size} selected
                                  </p>
                                  <div className="flex items-center gap-3">
                                    <button
                                      type="button"
                                      className="text-[12px] font-medium text-[#2a5af5] disabled:opacity-40"
                                      onClick={selectAllVisible}
                                      disabled={filteredPeople.length === 0 || peopleLoading}
                                    >
                                      Select all {filteredPeople.length} {peopleSearch.trim() ? "results" : "contacts"}
                                    </button>
                                    {selectedLeadIds.size > 0 && (
                                      <button type="button" className="text-[12px] font-medium text-[#667085]" onClick={clearSelection}>
                                        Clear selection
                                      </button>
                                    )}
                                  </div>
                                </div>
                                {peopleLoading ? (
                                  <p className="flex items-center gap-2 px-3 py-6 text-[13px] text-[#667085]">
                                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                                    Loading contacts…
                                  </p>
                                ) : peopleError ? (
                                  <div className="px-3 py-6 text-center text-[13px] text-[#667085]">
                                    <p>Could not load your contacts.</p>
                                    <button type="button" className="mt-2 font-medium text-[#2a5af5]" onClick={() => void loadPeople()}>
                                      Try again
                                    </button>
                                  </div>
                                ) : filteredPeople.length === 0 ? (
                                  <p className="px-3 py-6 text-center text-[13px] text-[#667085]">
                                    {peopleSearch.trim() ? (
                                      <>No contacts match “{peopleSearch.trim()}”. Try another search.</>
                                    ) : (
                                      <>
                                        No contacts with a phone number.{" "}
                                        <Link to="/organization/crm/contacts" className="font-medium text-[#2a5af5] underline">
                                          Add contacts
                                        </Link>
                                      </>
                                    )}
                                  </p>
                                ) : (
                                  <div className="max-h-[24rem] divide-y divide-[#eef1f5] overflow-y-auto">
                                    {filteredPeople.slice(0, visiblePeople).map((p) => {
                                      const on = selectedLeadIds.has(p.id);
                                      return (
                                        <label
                                          key={p.id}
                                          className={cn(
                                            "flex cursor-pointer items-center gap-3 px-3 py-2.5 text-[13px]",
                                            on ? "bg-[#f0f4ff]" : "hover:bg-[#f8fafc]",
                                          )}
                                        >
                                          <input
                                            type="checkbox"
                                            className="h-4 w-4 shrink-0 accent-[#2a5af5]"
                                            checked={on}
                                            onChange={() => togglePerson(p.id)}
                                          />
                                          <span className="min-w-0 flex-1">
                                            <span className="block break-words font-medium text-[#1a1a1a]">{leadLabel(p)}</span>
                                            <span className="block break-words text-[12px] text-[#667085]">
                                              {p.mobile}
                                              {p.business_name && p.business_name !== leadLabel(p) ? ` · ${p.business_name}` : ""}
                                              {p.city ? ` · ${p.city}` : ""}
                                            </span>
                                          </span>
                                        </label>
                                      );
                                    })}
                                    {filteredPeople.length > visiblePeople && (
                                      <button
                                        type="button"
                                        className="w-full px-3 py-3 text-[12px] font-medium text-[#2a5af5] hover:bg-[#f8fafc]"
                                        onClick={() => setVisiblePeople((n) => n + 100)}
                                      >
                                        Show more contacts ({visiblePeople} of {filteredPeople.length} shown)
                                      </button>
                                    )}
                                  </div>
                                )}
                              </div>
                              <p className="mt-2 text-[12px] text-[#667085]">
                                Only contacts with a phone number are listed. Your selection stays saved while you search.
                              </p>
                            </div>
                          ) : (
                            <div className="mt-5 rounded-lg bg-[#f8fafc] p-4">
                              <p className="text-[13px] font-medium text-[#344054]">
                                This message will go to{" "}
                                {group === "all_leads"
                                  ? "all leads in your CRM"
                                  : group === "new_leads"
                                    ? "all leads marked as New"
                                    : "all your customers"}
                                {search.trim() ? ` matching “${search.trim()}”` : ""}.
                              </p>
                              <Label htmlFor="group-search" className="mt-4 block text-[12px] text-[#667085]">
                                Narrow down this group (optional)
                              </Label>
                              <Input
                                id="group-search"
                                className="mt-1 h-10 bg-white"
                                value={search}
                                onChange={(e) => {
                                  setSearch(e.target.value);
                                  setPreview(null);
                                  setIHavePermission(false);
                                }}
                                placeholder="Only include a matching name or phone"
                              />
                              <p className="mt-2 text-[12px] text-[#667085]">
                                Leave this empty to include the whole group. You’ll see the exact recipient count before sending.
                              </p>
                            </div>
                          )}

                          <div className="mt-5 flex flex-wrap items-center justify-between gap-3 border-t border-[#eef1f5] pt-4">
                            <p className="text-[12px] text-[#667085]">
                              {hasRecipients ? audienceTitle : "Select at least one person to continue."}
                            </p>
                            <Button
                              type="button"
                              className="h-10 bg-[#2a5af5] text-white hover:bg-[#214ad1]"
                              disabled={!hasRecipients || locked}
                              onClick={() => goToStep(2)}
                            >
                              Next: choose message
                              <ArrowRight className="h-4 w-4" />
                            </Button>
                          </div>
                        </section>
                      )}

                      {step === 2 && (
                        <section aria-labelledby="campaign-message">
                          <div className="flex flex-wrap items-start justify-between gap-2">
                            <div>
                              <h2 id="campaign-message" className="text-[17px] font-semibold text-[#1a1a1a]">
                                What would you like to send?
                              </h2>
                              <p className="mt-1 text-[13px] text-[#667085]">
                                Choose a message approved by WhatsApp. Personal details are filled in for each recipient.
                              </p>
                            </div>
                            <Link to="/organization/crm/templates" className="text-[12px] font-medium text-[#2a5af5] hover:underline">
                              Manage templates
                            </Link>
                          </div>
                          {templates.length === 0 ? (
                            <div className="mt-4 rounded-lg bg-[#fff8e6] px-4 py-4 text-[13px] text-[#7a5b00]">
                              No approved messages yet.{" "}
                              <Link to="/organization/crm/templates" className="font-medium text-[#2a5af5] underline">
                                Create a template
                              </Link>{" "}
                              and wait for WhatsApp to approve it.
                            </div>
                          ) : (
                            <div className="mt-4 space-y-3">
                              {templates.length > 4 && (
                                <div className="relative">
                                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[#98a2b3]" />
                                  <Input
                                    aria-label="Search messages"
                                    className="h-10 pl-9"
                                    value={templateSearch}
                                    onChange={(e) => setTemplateSearch(e.target.value)}
                                    placeholder="Search messages"
                                  />
                                </div>
                              )}
                              <div className="max-h-[30rem] space-y-2 overflow-y-auto pr-1">
                                {filteredTemplates.length === 0 && (
                                  <p className="rounded-lg bg-[#f8fafc] px-3 py-6 text-center text-[13px] text-[#667085]">
                                    No messages match your search.
                                  </p>
                                )}
                                {filteredTemplates.map((t) => {
                                  const on = templateId === t.id;
                                  const body = extractTemplateBodyText(t.components_json, t.content);
                                  const templateMaps = buildDefaultMappings(t, audience.sources || ["lead"]);
                                  const readableBody = body.replace(/\{\{(\d+)\}\}/g, (token) => {
                                    const m = templateMaps.find((map) => map.placeholder === token);
                                    return m ? `[${fieldLabel(m.source_key)}]` : token;
                                  });
                                  return (
                                    <button
                                      key={t.id}
                                      type="button"
                                      aria-pressed={on}
                                      title={t.template_name}
                                      onClick={() => {
                                        setTemplateId(t.id);
                                        setError(null);
                                      }}
                                      className={cn(
                                        "flex w-full items-start gap-3 rounded-lg border px-3 py-3 text-left transition",
                                        on ? "border-[#2a5af5] bg-[#f0f4ff]" : "border-[#e6eaf0] hover:bg-[#f8fafc]",
                                      )}
                                    >
                                      <span
                                        className={cn(
                                          "mt-0.5 flex h-5 w-5 shrink-0 items-center justify-center rounded-full border",
                                          on ? "border-[#2a5af5] bg-[#2a5af5] text-white" : "border-[#d0d5dd]",
                                        )}
                                      >
                                        {on ? <Check className="h-3 w-3" /> : null}
                                      </span>
                                      <span className="min-w-0 flex-1">
                                        <span className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
                                          <span className="break-words text-[14px] font-semibold text-[#1a1a1a]">
                                            {readableName(t.template_name)}
                                          </span>
                                          <span className="text-[11px] text-[#667085]">{languageLabel(t.language_code || "")}</span>
                                        </span>
                                        <span className="mt-1 line-clamp-2 whitespace-pre-line text-[13px] leading-5 text-[#667085]">
                                          {readableBody}
                                        </span>
                                      </span>
                                    </button>
                                  );
                                })}
                              </div>
                            </div>
                          )}
                          <div className="mt-5 flex flex-wrap justify-between gap-2 border-t border-[#eef1f5] pt-4">
                            <Button type="button" variant="outline" className="h-10" onClick={() => goToStep(1)}>
                              <ArrowLeft className="h-4 w-4" />
                              Back
                            </Button>
                            <Button
                              type="button"
                              className="h-10 bg-[#2a5af5] text-white hover:bg-[#214ad1]"
                              disabled={!templateId || locked}
                              onClick={() => goToStep(3)}
                            >
                              {busy ? (
                                <>
                                  <Loader2 className="h-3.5 w-3.5 animate-spin" />
                                  Checking recipients…
                                </>
                              ) : (
                                <>
                                  Next: review & send
                                  <ArrowRight className="h-4 w-4" />
                                </>
                              )}
                            </Button>
                          </div>
                        </section>
                      )}

                      {step === 3 && (
                        <section aria-labelledby="campaign-review">
                          <h2 id="campaign-review" className="text-[17px] font-semibold text-[#1a1a1a]">
                            Review before sending
                          </h2>
                          <p className="mb-4 mt-1 text-[13px] text-[#667085]">
                            Check the recipients and message. Messages are sent only when you click Send.
                          </p>

                          <div className="grid divide-y divide-[#eef1f5] rounded-lg border border-[#e6eaf0] sm:grid-cols-2 sm:divide-y-0">
                            <div className="flex items-center justify-between gap-3 px-4 py-3">
                              <div className="min-w-0">
                                <p className="text-[11px] text-[#667085]">Recipients</p>
                                <p className="break-words text-[14px] font-medium text-[#1a1a1a]">
                                  {audienceTitle}
                                  {group !== "pick_people" && search.trim() ? ` matching “${search.trim()}”` : ""}
                                </p>
                              </div>
                              <button type="button" className="text-[12px] font-medium text-[#2a5af5]" onClick={() => goToStep(1)}>
                                Change
                              </button>
                            </div>
                            <div className="flex items-center justify-between gap-3 px-4 py-3">
                              <div className="min-w-0">
                                <p className="text-[11px] text-[#667085]">Message</p>
                                <p className="break-words text-[14px] font-medium text-[#1a1a1a]">
                                  {selectedTemplate ? readableName(selectedTemplate.template_name) : "—"}
                                </p>
                              </div>
                              <button type="button" className="text-[12px] font-medium text-[#2a5af5]" onClick={() => goToStep(2)}>
                                Change
                              </button>
                            </div>
                            <div className="px-4 py-2 sm:col-span-2 sm:border-t sm:border-[#eef1f5]">
                              <p className="text-[11px] text-[#667085]">Sending from</p>
                              <p className="text-[14px] font-medium text-[#1a1a1a]">{activeConnection?.label || "—"}</p>
                            </div>
                          </div>

                          {preview ? (
                            <div className="mt-4 space-y-4">
                              <div className="grid grid-cols-2 gap-3">
                                <div className="rounded-lg bg-emerald-50 p-4">
                                  <p className="text-[24px] font-semibold leading-none text-emerald-800">{preview.eligible_count}</p>
                                  <p className="mt-1.5 text-[13px] text-emerald-800">Will receive the message</p>
                                </div>
                                <div className="rounded-lg bg-[#f2f4f7] p-4">
                                  <p className="text-[24px] font-semibold leading-none text-[#344054]">{preview.excluded_count}</p>
                                  <p className="mt-1.5 text-[13px] text-[#475467]">Will be skipped</p>
                                </div>
                              </div>

                              {preview.excluded_count > 0 && (
                                <div className="rounded-lg border border-[#e6eaf0] px-4 py-3">
                                  <p className="mb-2 text-[13px] font-medium text-[#344054]">Why some people are skipped</p>
                                  <ul className="space-y-1.5 text-[13px] text-[#667085]">
                                    {Object.entries(preview.exclusion_reasons || {})
                                      .filter(([, count]) => count > 0)
                                      .map(([reason, count]) => (
                                        <li key={reason} className="flex justify-between gap-3">
                                          <span>{exclusionLabel(reason)}</span>
                                          <span className="font-medium text-[#344054]">{count}</span>
                                        </li>
                                      ))}
                                  </ul>
                                </div>
                              )}

                              {(missingConsentCount > 0 || iHavePermission) && (
                                <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-[#f0c36d] bg-[#fff8e6] px-4 py-3 text-[13px] text-[#5c4b1f]">
                                  <input
                                    type="checkbox"
                                    className="mt-0.5 h-4 w-4 shrink-0 accent-[#2a5af5]"
                                    checked={iHavePermission}
                                    disabled={busy}
                                    onChange={(e) => {
                                      const next = e.target.checked;
                                      setIHavePermission(next);
                                      void countPeople({ attestedConsent: next });
                                    }}
                                  />
                                  <span>
                                    <strong>These people agreed to receive WhatsApp messages from me.</strong>
                                    <span className="mt-1 block text-[12px] leading-5">
                                      {missingConsentCount > 0
                                        ? `Confirm only if ${peopleCount(missingConsentCount)} without recorded permission agreed to hear from you. `
                                        : "Your confirmation includes people without recorded permission. "}
                                      People who opted out will still be skipped.
                                    </span>
                                  </span>
                                </label>
                              )}

                              {preview.eligible_count === 0 && (
                                <p className="rounded-lg bg-amber-50 px-4 py-3 text-[13px] text-amber-900">
                                  {preview.selected_count === 0
                                    ? "No contacts were found in this group. Change the recipients to continue."
                                    : missingConsentCount > 0
                                      ? "No one can receive this message yet. Confirm permission above or choose different recipients."
                                      : "No one in this group can receive this message. Choose different recipients."}
                                </p>
                              )}

                              {preview.samples?.length ? (
                                <details className="rounded-lg border border-[#e6eaf0] px-4 py-3">
                                  <summary className="cursor-pointer text-[13px] font-medium text-[#344054]">
                                    See example recipients
                                  </summary>
                                  <ul className="mt-3 divide-y divide-[#eef1f5] text-[13px] text-[#344054]">
                                    {preview.samples.map((s, i) => (
                                      <li key={`${s.phone_normalized}-${i}`} className="flex flex-wrap items-center justify-between gap-2 py-2">
                                        <span className="break-words">
                                          {s.display_name || "Contact"}
                                          <span className="block text-[12px] text-[#667085]">{s.phone_normalized}</span>
                                        </span>
                                        <span className={cn("text-[12px]", s.eligibility_status === "eligible" ? "text-emerald-700" : "text-[#667085]")}>
                                          {s.eligibility_status === "eligible" ? "Will receive" : exclusionLabel(s.exclusion_reason) || "Skipped"}
                                        </span>
                                      </li>
                                    ))}
                                  </ul>
                                </details>
                              ) : null}
                            </div>
                          ) : (
                            <div className="mt-4 rounded-lg bg-[#f8fafc] p-4 text-[13px] text-[#667085]">
                              <p>The recipient count needs to be checked again.</p>
                              <Button type="button" variant="outline" className="mt-3" onClick={() => void countPeople()}>
                                Check recipients
                              </Button>
                            </div>
                          )}

                          <div className="mt-5 flex flex-wrap items-center justify-between gap-2 border-t border-[#eef1f5] pt-4">
                            <Button type="button" variant="outline" className="h-10" onClick={() => goToStep(2)} disabled={busy}>
                              <ArrowLeft className="h-4 w-4" />
                              Back
                            </Button>
                            <div className="flex flex-wrap gap-2">
                              {preview && (preview.eligible_count <= 0 || iHavePermission) && (
                                <Button type="button" variant="outline" className="h-10" disabled={busy} onClick={() => void countPeople()}>
                                  Check again
                                </Button>
                              )}
                              <Button
                                type="button"
                                className="h-10 gap-2 bg-[#008f72] px-5 text-[14px] text-white hover:bg-[#007a61]"
                                disabled={locked || !preview || preview.eligible_count <= 0 || !templateId}
                                onClick={() => void sendNow()}
                              >
                                {busy ? (
                                  <>
                                    <Loader2 className="h-4 w-4 animate-spin" />
                                    {sendingRef.current ? "Sending…" : "Checking…"}
                                  </>
                                ) : (
                                  <>
                                    <Send className="h-4 w-4" />
                                    {preview && preview.eligible_count > 0
                                      ? `Send to ${peopleCount(preview.eligible_count)}`
                                      : "Send now"}
                                  </>
                                )}
                              </Button>
                            </div>
                          </div>
                        </section>
                      )}
                    </fieldset>

                    <aside aria-label="Message preview" className={cn("min-w-0 overflow-hidden rounded-xl border border-[#e6eaf0] bg-white", wideLayout && "sticky top-0")}>
                      <div className="border-b border-[#e6eaf0] px-4 py-3">
                        <h2 className="text-[14px] font-semibold text-[#1a1a1a]">Message preview</h2>
                        <p className="mt-0.5 text-[12px] text-[#667085]">What your recipient will see on WhatsApp</p>
                      </div>
                      <div className="bg-[#efeae2] p-4">
                        {selectedTemplate ? (
                          <div className="rounded-lg rounded-tl-none bg-white p-3 shadow-sm">
                            {messageParts.header && (
                              <div className="mb-2 text-[13px] font-semibold text-[#1a1a1a]">
                                {messageParts.header.text ? (
                                  renderPreviewText(messageParts.header.text)
                                ) : messageParts.header.format && messageParts.header.format !== "NONE" ? (
                                  <span className="block rounded bg-[#f2f4f7] px-3 py-2 text-[12px] font-normal text-[#667085]">
                                    Attachment: {readableName(messageParts.header.format.toLowerCase())}
                                  </span>
                                ) : null}
                              </div>
                            )}
                            <p className="whitespace-pre-wrap break-words text-[13px] leading-6 text-[#1a1a1a]">
                              {renderPreviewText(messageParts.body)}
                            </p>
                            {messageParts.footer && (
                              <p className="mt-2 text-[11px] text-[#667085]">{messageParts.footer}</p>
                            )}
                            {messageParts.buttons.length > 0 && (
                              <div className="mt-3 border-t border-[#eef1f5]">
                                {messageParts.buttons.map((b, i) => (
                                  <p key={i} className="border-b border-[#eef1f5] py-2 text-center text-[12px] text-[#027eb5] last:border-b-0">
                                    {b.text}
                                  </p>
                                ))}
                              </div>
                            )}
                          </div>
                        ) : (
                          <p className="py-8 text-center text-[13px] text-[#475467]">Choose a message to see a preview.</p>
                        )}
                      </div>
                      {selectedTemplate && (
                        <div className="space-y-3 px-4 py-3">
                          {previewCandidates.length > 1 ? (
                            <div>
                              <Label htmlFor="preview-person" className="text-[12px] text-[#667085]">
                                Preview for
                              </Label>
                              <select
                                id="preview-person"
                                className="mt-1 h-9 w-full rounded-lg border border-[#e6eaf0] bg-white px-2 text-[13px]"
                                value={previewPerson?.id || 0}
                                onChange={(e) => setPreviewPersonId(Number(e.target.value))}
                              >
                                {previewCandidates.map((p) => (
                                  <option key={p.id} value={p.id}>
                                    {leadLabel(p)}
                                  </option>
                                ))}
                              </select>
                            </div>
                          ) : (
                            <p className="text-[12px] text-[#667085]">
                              {previewPerson
                                ? `Preview for ${leadLabel(previewPerson)}`
                                : "Bracketed details will be filled in separately for each recipient."}
                            </p>
                          )}
                          {mappings.length > 0 && (
                            <details>
                              <summary className="cursor-pointer text-[12px] font-medium text-[#475467]">
                                How personal details are filled in
                              </summary>
                              <ul className="mt-2 space-y-1.5 text-[12px] text-[#667085]">
                                {mappings.map((m) => (
                                  <li key={m.placeholder}>
                                    <span className="font-medium text-[#344054]">{fieldLabel(m.source_key)}</span>
                                    {" — "}
                                    {m.source_key === "organisation_name"
                                      ? "taken from your organization"
                                      : "taken from each recipient's details"}
                                  </li>
                                ))}
                              </ul>
                              <Link to="/organization/crm/templates" className="mt-2 inline-block text-[12px] font-medium text-[#2a5af5] underline">
                                Edit template details
                              </Link>
                            </details>
                          )}
                        </div>
                      )}
                    </aside>
                  </div>
                </>
              )}
            </>
          )}

          {view === "history" && (
            <section aria-labelledby="campaign-history">
              <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
                <div>
                  <h2 id="campaign-history" className="text-[17px] font-semibold text-[#1a1a1a]">Message history</h2>
                  <p className="mt-1 text-[13px] text-[#667085]">Your latest 30 campaigns. Sending updates appear automatically.</p>
                </div>
                <Link to="/organization/crm/reports" className="text-[13px] font-medium text-[#2a5af5] hover:underline">
                  View full reports
                </Link>
              </div>

              {listError && (
                <p className="mb-3 rounded-lg bg-red-50 px-4 py-3 text-[13px] text-red-700" role="alert">
                  Could not load message history.{" "}
                  <button type="button" className="font-medium underline" onClick={() => void loadList()}>
                    Try again
                  </button>
                </p>
              )}

              {list.length > 0 && (
                <div className="mb-3 flex flex-col gap-2 sm:flex-row">
                  <div className="relative flex-1">
                    <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[#98a2b3]" />
                    <Input
                      aria-label="Search message history"
                      className="h-10 bg-white pl-9"
                      placeholder="Search previous messages"
                      value={historySearch}
                      onChange={(e) => setHistorySearch(e.target.value)}
                    />
                  </div>
                  <select
                    aria-label="Filter message history"
                    className="h-10 rounded-lg border border-[#e6eaf0] bg-white px-3 text-[13px]"
                    value={historyFilter}
                    onChange={(e) => setHistoryFilter(e.target.value as typeof historyFilter)}
                  >
                    <option value="all">All messages</option>
                    <option value="active">In progress</option>
                    <option value="sent">Sent</option>
                    <option value="issues">Needs attention</option>
                  </select>
                </div>
              )}

              {loading ? (
                <p className="flex items-center gap-2 rounded-xl bg-white p-6 text-[13px] text-[#667085]">
                  <Loader2 className="h-3.5 w-3.5 animate-spin" />
                  Loading history…
                </p>
              ) : filteredHistory.length === 0 ? (
                !listError || list.length > 0 ? (
                  <div className="rounded-xl border border-dashed border-[#d0d5dd] bg-white px-4 py-10 text-center">
                    <Megaphone className="mx-auto h-8 w-8 text-[#d0d5dd]" />
                    <p className="mt-2 text-[14px] font-medium text-[#344054]">
                      {list.length === 0 ? "You haven't sent any campaigns yet." : "No messages match these filters."}
                    </p>
                    {list.length === 0 && (
                      <Button type="button" className="mt-4 bg-[#2a5af5] text-white hover:bg-[#214ad1]" onClick={() => openView("new")}>
                        Create a message
                      </Button>
                    )}
                  </div>
                ) : null
              ) : (
                <div className="space-y-3">
                  {filteredHistory.map((c) => {
                    const status = (c.status || "").toLowerCase();
                    const unsent = ["draft", "ready", "failed", "validating"].includes(status);
                    return (
                      <article key={c.id} className="rounded-xl border border-[#e6eaf0] bg-white p-4">
                        <div className="flex flex-wrap items-start justify-between gap-3">
                          <div className="min-w-0 flex-1">
                            <div className="flex flex-wrap items-center gap-2">
                              <h3 className="break-words text-[14px] font-semibold text-[#1a1a1a]" title={c.name}>
                                {campaignTitle(c)}
                              </h3>
                              <span className={cn("rounded-full px-2 py-0.5 text-[11px] font-medium", statusTone(c.status))}>
                                {statusLabel(c.status)}
                              </span>
                            </div>
                            <p className="mt-1 text-[12px] text-[#667085]">
                              {[
                                campaignAudience(c),
                                formatDate(c.created_at),
                                c.business_phone ? `From ${c.business_phone}` : "",
                              ]
                                .filter(Boolean)
                                .join(" · ")}
                            </p>
                            {status === "scheduled" && c.scheduled_at && (
                              <p className="mt-1 text-[12px] text-blue-700">Scheduled for {formatDate(c.scheduled_at)}</p>
                            )}
                          </div>
                          {["queued", "dispatching", "paused", "ready", "scheduled"].includes(status) && (
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              className="h-8 text-[12px]"
                              onClick={() => void stopSend(c)}
                            >
                              Stop sending
                            </Button>
                          )}
                        </div>

                        <dl className="mt-3 grid grid-cols-3 gap-2 rounded-lg bg-[#f8fafc] p-3 sm:grid-cols-5">
                          {[
                            { label: "Recipients", value: c.eligible_count },
                            { label: "Sent to WhatsApp", value: c.accepted_count },
                            { label: "Delivered", value: c.delivered_count },
                            { label: "Read", value: c.read_count },
                            { label: "Failed", value: c.failed_count },
                          ].map((stat) => (
                            <div key={stat.label}>
                              <dt className="text-[11px] text-[#667085]">{stat.label}</dt>
                              <dd className={cn("mt-0.5 text-[15px] font-semibold", stat.label === "Failed" && (stat.value ?? 0) > 0 ? "text-red-600" : "text-[#1a1a1a]")}>
                                {stat.value ?? 0}
                              </dd>
                            </div>
                          ))}
                        </dl>

                        {unsent && (
                          <p className="mt-3 text-[12px] text-[#b45309]">
                            {status === "validating"
                              ? "Checking this message and its recipients…"
                              : c.validation_summary && !c.validation_summary.startsWith("Ready:")
                                ? c.validation_summary
                                : "This campaign has not been sent. Start a new message to try again."}
                          </p>
                        )}
                        <CampaignRecipients campaign={c} />
                      </article>
                    );
                  })}
                </div>
              )}
            </section>
          )}

          {followupsOpened && (
            <div hidden={view !== "followups"} className="rounded-xl border border-[#e6eaf0] bg-white p-4 sm:p-5">
              <CrmWhatsAppDripSequencesSection />
            </div>
          )}
        </div>
      </div>
    </div>
  );
}

function recipientStatus(r: WhatsAppCampaignRecipientDto): string {
  if (r.eligibility_status === "excluded") {
    return r.exclusion_reason ? `Skipped: ${exclusionLabel(r.exclusion_reason)}` : "Skipped";
  }
  const provider = (r.provider_status || "").toLowerCase();
  const processing = (r.processing_status || "").toLowerCase();
  if (provider === "failed" || processing === "failed") return "Failed";
  if (provider === "read") return "Read";
  if (provider === "delivered") return "Delivered";
  if (provider === "sent" || provider === "accepted") return "Sent to WhatsApp";
  if (processing === "cancelled") return "Stopped";
  if (["pending", "queued", "ready", ""].includes(processing)) return "Waiting";
  if (processing === "accepted") return "Sent to WhatsApp";
  return readableName(provider || processing);
}

function CampaignRecipients({ campaign }: { campaign: WhatsAppCampaignDto }) {
  const [open, setOpen] = useState(false);
  const [rows, setRows] = useState<WhatsAppCampaignRecipientDto[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(false);
  const [retry, setRetry] = useState(0);
  const pageSize = 20;

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    setLoading(true);
    setError(false);
    campaignsApi
      .recipients(campaign.id, { limit: pageSize, offset: page * pageSize })
      .then((result) => {
        if (cancelled) return;
        setRows(result.items);
        setTotal(result.total);
      })
      .catch(() => {
        if (!cancelled) setError(true);
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [open, page, campaign.id, campaign.status, campaign.accepted_count, campaign.delivered_count, campaign.read_count, campaign.failed_count, retry]);

  return (
    <div className="mt-3 border-t border-[#eef1f5] pt-3">
      <button
        type="button"
        aria-expanded={open}
        className="text-[12px] font-medium text-[#2a5af5] hover:underline"
        onClick={() => setOpen((v) => !v)}
      >
        {open ? "Hide recipient details" : "View recipient details"}
      </button>
      {open && (
        <div className="mt-3">
          {loading ? (
            <p className="flex items-center gap-2 text-[12px] text-[#667085]">
              <Loader2 className="h-3.5 w-3.5 animate-spin" /> Loading recipients…
            </p>
          ) : error ? (
            <p className="text-[12px] text-red-700">
              Could not load recipients.{" "}
              <button type="button" className="underline" onClick={() => setRetry((n) => n + 1)}>
                Try again
              </button>
            </p>
          ) : rows.length === 0 ? (
            <p className="text-[12px] text-[#667085]">No recipient details are available for this campaign.</p>
          ) : (
            <>
              <ul className="divide-y divide-[#eef1f5]">
                {rows.map((r) => (
                  <li key={r.id} className="flex flex-wrap items-start justify-between gap-2 py-2 text-[13px]">
                    <div className="min-w-0">
                      <p className="break-words font-medium text-[#344054]">{r.display_name || "Contact"}</p>
                      <p className="text-[12px] text-[#667085]">{r.phone_normalized}</p>
                    </div>
                    <div className="min-w-0 text-left sm:max-w-[50%] sm:text-right">
                      <p className="text-[12px] text-[#475467]">{recipientStatus(r)}</p>
                      {r.error_message && <p className="break-words text-[12px] text-red-600">{r.error_message}</p>}
                    </div>
                  </li>
                ))}
              </ul>
              {total > pageSize && (
                <div className="mt-2 flex items-center justify-between gap-2 text-[12px] text-[#667085]">
                  <Button type="button" variant="outline" size="sm" disabled={page === 0} onClick={() => setPage((p) => p - 1)}>
                    Previous
                  </Button>
                  <span>
                    {page * pageSize + 1}–{Math.min((page + 1) * pageSize, total)} of {total}
                  </span>
                  <Button type="button" variant="outline" size="sm" disabled={(page + 1) * pageSize >= total} onClick={() => setPage((p) => p + 1)}>
                    Next
                  </Button>
                </div>
              )}
            </>
          )}
        </div>
      )}
    </div>
  );
}
