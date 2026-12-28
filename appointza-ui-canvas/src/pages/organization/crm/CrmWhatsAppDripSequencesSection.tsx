import { useCallback, useEffect, useState } from "react";
import { Loader2, Plus, RefreshCw, Repeat } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useAuth } from "@/contexts/AuthContext";
import { resolveOrganisationId } from "@/utils/organisationContext.util";
import { OrganisationCommunicationIntegrationService } from "@/services/organisationCommunicationIntegration.service";
import { WhatsAppTemplateService } from "@/services/whatsappTemplate.service";
import { WhatsAppDripSequenceService } from "@/services/whatsappDripSequence.service";
import type { WhatsAppTemplateDto } from "@/models/whatsappTemplate.model";
import { collectPlaceholderIndexes } from "@/utils/whatsappTemplate.util";
import { parseTemplateMappingKeys } from "@/utils/whatsappTemplateParams.util";
import type { WhatsAppDripSequenceDto } from "@/models/whatsappDripSequence.model";

const dripApi = new WhatsAppDripSequenceService();
const integrationsApi = new OrganisationCommunicationIntegrationService();
const templatesApi = new WhatsAppTemplateService();

type DraftStep = {
  step_index: number;
  delay_days: number;
  message_template_id: number;
};

function apiError(err: unknown, fallback: string): string {
  return (
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ||
    (err instanceof Error ? err.message : fallback)
  );
}

/**
 * Drip follow-up sequences (multi-step templates). Shown below one-shot campaigns.
 */
export function CrmWhatsAppDripSequencesSection() {
  const { user } = useAuth();
  const orgId = resolveOrganisationId(user?.organisationid);

  const [list, setList] = useState<WhatsAppDripSequenceDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [connections, setConnections] = useState<Array<{ id: number; label: string }>>([]);
  const [templates, setTemplates] = useState<WhatsAppTemplateDto[]>([]);

  const [name, setName] = useState("");
  const [connectionId, setConnectionId] = useState(0);
  const [dailyLimit, setDailyLimit] = useState(40);
  const [steps, setSteps] = useState<DraftStep[]>([
    { step_index: 0, delay_days: 0, message_template_id: 0 },
    { step_index: 1, delay_days: 3, message_template_id: 0 },
  ]);

  const loadList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setList(await dripApi.select({ limit: 30 }));
    } catch (err) {
      setError(apiError(err, "Failed to load drip sequences."));
      setList([]);
    } finally {
      setLoading(false);
    }
  }, []);

  const loadConnections = useCallback(async () => {
    if (!orgId) return;
    const integrations = await integrationsApi.select({
      organisation_id: orgId,
      provider: "whatsapp",
    });
    const conns = integrations
      .filter((i) => i.provider === "whatsapp" && i.status === "connected" && i.whatsapp?.id)
      .map((i) => ({
        id: i.whatsapp!.id,
        label: i.whatsapp!.business_phone || i.connection_name || `Connection ${i.whatsapp!.id}`,
      }));
    setConnections(conns);
    if (!connectionId && conns[0]?.id) setConnectionId(conns[0].id);
    const approved = await templatesApi.select({ status: "approved", limit: 100 });
    setTemplates(
      approved.filter(
        (t) => !conns[0]?.id || !t.whatsapp_connection_id || t.whatsapp_connection_id === conns[0].id,
      ),
    );
  }, [orgId, connectionId]);

  useEffect(() => {
    void loadList();
    void loadConnections();
  }, [loadList, loadConnections]);

  useEffect(() => {
    if (!connectionId) return;
    templatesApi.select({ status: "approved", limit: 100 }).then((approved) => {
      setTemplates(
        approved.filter(
          (t) => !t.whatsapp_connection_id || t.whatsapp_connection_id === connectionId,
        ),
      );
    });
  }, [connectionId]);

  const addStep = () => {
    setSteps((prev) => [
      ...prev,
      {
        step_index: prev.length,
        delay_days: 2,
        message_template_id: templates[0]?.id || 0,
      },
    ]);
  };

  const saveAndActivate = async () => {
    if (!name.trim() || connectionId <= 0) {
      setError("Name and WhatsApp connection are required.");
      return;
    }
    if (steps.some((s) => s.message_template_id <= 0)) {
      setError("Each step needs an approved template.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await dripApi.create({
        whatsapp_connection_id: connectionId,
        name: name.trim(),
        status: "active",
        category: "marketing",
        daily_send_limit: dailyLimit,
        steps: steps.map((s, idx) => {
          const tpl = templates.find((t) => t.id === s.message_template_id) || null;
          const body = tpl?.content || "";
          const indexes = collectPlaceholderIndexes(body);
          const keys = parseTemplateMappingKeys(tpl?.variable_mappings_json, indexes, tpl?.category, body);
          return {
            step_index: idx,
            delay_days: s.delay_days,
            message_template_id: s.message_template_id,
            variable_mapping: indexes.map((n) => ({
              placeholder: `{{${n}}}`,
              source_type: "field" as const,
              source_key: keys[n] || (n === 1 ? "lead_name" : "business_name"),
              fixed_value: "",
              fallback_value: n === 1 ? "there" : "your property",
              allow_empty: false,
            })),
          };
        }),
      });
      await dripApi.enroll(created.id, {
        audience: { sources: ["lead"], search: "", limit: 2000 },
      });
      setName("");
      await loadList();
    } catch (err) {
      setError(apiError(err, "Could not save drip sequence."));
    } finally {
      setBusy(false);
    }
  };

  const enrollLeads = async (seq: WhatsAppDripSequenceDto) => {
    setBusy(true);
    try {
      const result = await dripApi.enroll(seq.id, {
        audience: { sources: ["lead"], search: "", limit: 2000 },
      });
      window.alert(`Enrolled ${result.enrolled_count} leads (${result.skipped_count} skipped).`);
      await loadList();
    } catch (err) {
      setError(apiError(err, "Enroll failed."));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
        <div>
          <h3 className="flex items-center gap-2 text-[17px] font-semibold text-[#1a1a1a]">
            <Repeat className="h-4 w-4 text-[#2a5af5]" />
            Automatic follow-ups
          </h3>
          <p className="mt-0.5 text-[13px] text-[#5b6572]">
            Send your leads a series of messages over several days. Follow-ups stop automatically when a person replies or opts out.
          </p>
        </div>
        <Button type="button" variant="outline" size="sm" className="h-8 gap-1.5" onClick={() => void loadList()}>
          <RefreshCw className="h-3.5 w-3.5" />
          Refresh
        </Button>
      </div>

      {error && (
        <p className="mb-3 rounded-md bg-red-50 px-3 py-2 text-[12px] text-red-700">{error}</p>
      )}

      <div className="mb-6 rounded-lg border border-[#e6eaf0] bg-[#f8fafc] p-4">
        <p className="mb-3 text-[14px] font-semibold text-[#1a1a1a]">Create a follow-up series</p>
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <Label className="text-[11px] text-[#5b6572]">Name</Label>
            <Input value={name} onChange={(e) => setName(e.target.value)} className="mt-1 h-9 text-[13px]" />
          </div>
          <div>
            <Label className="text-[11px] text-[#5b6572]">Send from</Label>
            <Select
              value={connectionId ? String(connectionId) : undefined}
              onValueChange={(v) => setConnectionId(Number(v))}
            >
              <SelectTrigger className="mt-1 h-9 text-[12px]">
                <SelectValue placeholder="Select connection" />
              </SelectTrigger>
              <SelectContent>
                {connections.map((c) => (
                  <SelectItem key={c.id} value={String(c.id)}>
                    {c.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div>
            <Label className="text-[11px] text-[#5b6572]">Daily send limit</Label>
            <Input
              type="number"
              min={1}
              max={500}
              value={dailyLimit}
              onChange={(e) => setDailyLimit(Number(e.target.value) || 40)}
              className="mt-1 h-9 text-[13px]"
            />
          </div>
        </div>

        <form
          onSubmit={(e) => e.preventDefault()}
          className="mt-4 overflow-x-auto"
        >
          <table className="w-full min-w-[520px] text-left text-[12px]">
            <thead>
              <tr className="text-[#8b95a5]">
                <th className="pb-2 font-medium">Step</th>
                <th className="pb-2 font-medium">Days to wait</th>
                <th className="pb-2 font-medium">Template</th>
              </tr>
            </thead>
            <tbody>
              {steps.map((s, idx) => (
                <tr key={idx}>
                  <td className="py-1 pr-2">{idx + 1}</td>
                  <td className="py-1 pr-2">
                    <Input
                      type="number"
                      min={0}
                      value={s.delay_days}
                      onChange={(e) =>
                        setSteps((prev) =>
                          prev.map((row, i) =>
                            i === idx ? { ...row, delay_days: Number(e.target.value) || 0 } : row,
                          ),
                        )
                      }
                      className="h-8 w-24"
                    />
                  </td>
                  <td className="py-1">
                    <Select
                      value={s.message_template_id ? String(s.message_template_id) : undefined}
                      onValueChange={(v) =>
                        setSteps((prev) =>
                          prev.map((row, i) =>
                            i === idx ? { ...row, message_template_id: Number(v) } : row,
                          ),
                        )
                      }
                    >
                      <SelectTrigger className="h-8 text-[11px]">
                        <SelectValue placeholder="Template" />
                      </SelectTrigger>
                      <SelectContent>
                        {templates.map((t) => (
                          <SelectItem key={t.id} value={String(t.id)}>
                            {t.template_name} ({t.language_code})
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </form>

        <div className="mt-3 flex flex-wrap gap-2">
          <Button type="button" variant="outline" size="sm" onClick={addStep}>
            <Plus className="h-3.5 w-3.5" />
                Add message
          </Button>
          <Button
            type="button"
            size="sm"
            className="bg-[#2a5af5] hover:bg-[#214ad1]"
            disabled={busy}
            onClick={() => void saveAndActivate()}
          >
            {busy ? <Loader2 className="h-4 w-4 animate-spin" /> : null}
            Start follow-ups for all leads
          </Button>
        </div>
        <p className="mt-3 text-[12px] text-[#5b6572]">
          Starting this series adds up to 2,000 leads and begins sending according to the schedule above.
          The first message waits the number of days set in step 1; each later message waits after the previous one.
        </p>
      </div>

      {loading ? (
        <div className="flex items-center gap-2 py-6 text-[12px] text-[#5b6572]">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading sequences…
        </div>
      ) : list.length === 0 ? (
        <p className="text-[12px] text-[#5b6572]">No automatic follow-ups yet.</p>
      ) : (
        <div className="space-y-2">
          {list.map((s) => (
            <div
              key={s.id}
              className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-[#e6eaf0] px-3 py-2"
            >
              <div>
                <p className="text-[13px] font-medium text-[#1a1a1a]">{s.name}</p>
                <p className="text-[11px] text-[#8b95a5]">
                  {s.steps?.length || 0} messages · {s.active_enrollment_count} people receiving follow-ups · limit{" "}
                  {s.daily_send_limit}/day · {s.status}
                </p>
              </div>
              <div className="flex gap-2">
                {s.status === "active" && (
                  <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void enrollLeads(s)}>
                    Add leads
                  </Button>
                )}
                {s.status === "active" ? (
                  <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void dripApi.pause(s.id).then(loadList)}>
                    Pause
                  </Button>
                ) : s.status === "paused" ? (
                  <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void dripApi.resume(s.id).then(loadList)}>
                    Resume
                  </Button>
                ) : null}
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}