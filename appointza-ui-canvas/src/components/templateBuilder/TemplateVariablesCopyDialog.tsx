import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Copy, ExternalLink, RotateCcw, Sparkles } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useAuth } from "@/contexts/AuthContext";
import {
  buildAiBlockTemplatePrompt,
  buildAiTemplatePrompt,
  type TemplateBusinessContext,
} from "@/utils/templateVariablesGuide.util";
import { cn } from "@/lib/utils";
import { OrganisationService } from "@/services/organisation.service";
import { OrganisationSelectReq } from "@/models/organisation.model";
import { SiteDetailsService } from "@/services/siteDetails.service";
import type { TemplateBuilderPage } from "@/types/templateBuilder.types";
import {
  AI_SITE_CHIPS,
  type AiSiteChip,
  applyChipToPage,
  clonePageSnapshot,
  generateSitePageFromDescription,
} from "@/utils/templateBuilder/aiSiteGenerator";
import { generateTemplateHtml } from "@/utils/templateBuilder/html";

const GROK_CHAT_URL = "https://grok.com/";

async function copyTextReliable(text: string, selectEl?: HTMLTextAreaElement | null): Promise<boolean> {
  if (selectEl) {
    selectEl.focus();
    selectEl.select();
  }
  try {
    if (navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch {
    /* fall through */
  }
  try {
    return document.execCommand("copy");
  } catch {
    return false;
  }
}

function pageFromServerDraft(pageJson: string | undefined | null): TemplateBuilderPage | null {
  if (!pageJson) return null;
  try {
    const parsed = JSON.parse(pageJson) as TemplateBuilderPage;
    if (!parsed || !Array.isArray(parsed.blocks)) return null;
    return parsed;
  } catch {
    return null;
  }
}

type PromptMode = "html" | "blocks";

export default function TemplateVariablesCopyDialog({
  triggerClassName,
  triggerLabel = "Describe your website",
  locationId,
  locationName,
  onUseDesign,
  onPasteHtml,
}: {
  triggerClassName?: string;
  triggerLabel?: string;
  locationId?: number;
  locationName?: string;
  /** Called when the owner accepts a generated design — nothing goes live until they Save. */
  onUseDesign?: (page: TemplateBuilderPage) => void;
  /** Apply HTML returned from Grok / external AI into Advanced (HTML) mode. */
  onPasteHtml?: (html: string) => void;
}) {
  const { toast } = useToast();
  const { user } = useAuth();
  const [open, setOpen] = useState(false);
  const [promptMode, setPromptMode] = useState<PromptMode>("html");
  const [organisationLogoId, setOrganisationLogoId] = useState(0);
  const [organisationName, setOrganisationName] = useState("");
  const [theme, setTheme] = useState("");
  const [description, setDescription] = useState("");
  const [selectedChips, setSelectedChips] = useState<AiSiteChip[]>([]);
  const [draftPage, setDraftPage] = useState<TemplateBuilderPage | null>(null);
  const [history, setHistory] = useState<TemplateBuilderPage[]>([]);
  const [showAdvanced, setShowAdvanced] = useState(true);
  const [isGenerating, setIsGenerating] = useState(false);
  const [returnedHtml, setReturnedHtml] = useState("");
  const promptTextareaRef = useRef<HTMLTextAreaElement | null>(null);

  useEffect(() => {
    if (!open || !user?.organisationid) {
      return;
    }
    let cancelled = false;
    const loadOrganisation = async () => {
      try {
        const orgService = new OrganisationService();
        const req = new OrganisationSelectReq();
        req.id = user.organisationid;
        const response = await orgService.select(req);
        if (!cancelled) {
          setOrganisationLogoId(response?.[0]?.organisationlogo ?? 0);
          setOrganisationName(response?.[0]?.name ?? "");
        }
      } catch {
        if (!cancelled) {
          setOrganisationLogoId(0);
          setOrganisationName("");
        }
      }
    };
    void loadOrganisation();
    return () => {
      cancelled = true;
    };
  }, [open, user]);

  const businessContext = useMemo<TemplateBusinessContext>(
    () => ({
      organisationId: user?.organisationid ?? 0,
      organisationName,
      organisationLogoId,
      locationId: locationId ?? user?.locationid ?? 0,
      locationName: locationName ?? "",
      userEmail: user?.email,
      theme,
      siteFor: description,
      chips: selectedChips,
    }),
    [user, organisationName, organisationLogoId, locationId, locationName, theme, description, selectedChips],
  );

  const aiPromptText = useMemo(
    () =>
      promptMode === "blocks"
        ? buildAiBlockTemplatePrompt(businessContext)
        : buildAiTemplatePrompt(businessContext),
    [businessContext, promptMode],
  );

  const previewHtml = useMemo(() => {
    if (!draftPage) return "";
    return generateTemplateHtml(draftPage, draftPage.name || "Preview");
  }, [draftPage]);

  const pushHistory = useCallback((page: TemplateBuilderPage) => {
    setHistory((prev) => [clonePageSnapshot(page), ...prev].slice(0, 8));
  }, []);

  const handleGenerate = useCallback(async () => {
    if (!description.trim() && selectedChips.length === 0) {
      toast({
        title: "Add a description",
        description: "Describe your website or pick a starter chip.",
        variant: "destructive",
      });
      return;
    }
    setIsGenerating(true);
    try {
      if (draftPage) pushHistory(draftPage);
      let page: TemplateBuilderPage | null = null;
      try {
        const siteService = new SiteDetailsService();
        const draft = await siteService.generateTemplateDraft({
          description,
          chips: selectedChips,
          organisation_id: user?.organisationid ?? 0,
          organisation_location_id: locationId ?? user?.locationid ?? 0,
          organisation_name: organisationName,
          theme,
        });
        page = pageFromServerDraft(draft?.page_json);
      } catch {
        page = null;
      }
      if (!page) {
        page = generateSitePageFromDescription(description, selectedChips, {
          organisationName,
          theme,
        });
      }
      setDraftPage(page);
      toast({
        title: "Design ready",
        description: "Preview on the right. Use this design when you like it — nothing is live yet.",
      });
    } finally {
      setIsGenerating(false);
    }
  }, [
    description,
    selectedChips,
    draftPage,
    pushHistory,
    organisationName,
    theme,
    toast,
    user?.organisationid,
    user?.locationid,
    locationId,
  ]);

  const handleChip = useCallback(
    (chip: AiSiteChip) => {
      setSelectedChips((prev) =>
        prev.includes(chip) ? prev.filter((c) => c !== chip) : [...prev, chip],
      );
      if (draftPage) {
        pushHistory(draftPage);
        setDraftPage(applyChipToPage(draftPage, chip));
      }
    },
    [draftPage, pushHistory],
  );

  const handleUseDesign = useCallback(() => {
    if (!draftPage) return;
    onUseDesign?.(clonePageSnapshot(draftPage));
    toast({
      title: "Design applied",
      description: "Review the preview, then Save to publish.",
    });
    setOpen(false);
  }, [draftPage, onUseDesign, toast]);

  const handleRestore = useCallback(
    (index: number) => {
      const snapshot = history[index];
      if (!snapshot) return;
      if (draftPage) pushHistory(draftPage);
      setDraftPage(clonePageSnapshot(snapshot));
      setHistory((prev) => prev.filter((_, i) => i !== index));
    },
    [history, draftPage, pushHistory],
  );

  const handleCopy = useCallback(async () => {
    const ok = await copyTextReliable(aiPromptText, promptTextareaRef.current);
    if (ok) {
      toast({
        title: "Prompt copied",
        description:
          promptMode === "blocks"
            ? "Paste into Grok, then paste the JSON back below."
            : "Paste into Grok, then paste the HTML it returns into step 3 below.",
      });
      return;
    }
    toast({
      title: "Select & copy manually",
      description: "Clipboard blocked — the prompt is selected in the box; press Ctrl+C / Cmd+C.",
      variant: "destructive",
    });
  }, [aiPromptText, promptMode, toast]);

  const handleOpenGrok = useCallback(async () => {
    await handleCopy();
    window.open(GROK_CHAT_URL, "_blank", "noopener,noreferrer");
  }, [handleCopy]);

  const handleApplyReturnedHtml = useCallback(() => {
    const raw = returnedHtml.trim();
    if (!raw) {
      toast({
        title: "Paste the HTML from Grok first",
        variant: "destructive",
      });
      return;
    }
    if (raw.startsWith("{") && raw.includes('"builderVersion"')) {
      // Blocks JSON from Blocks AI mode
      try {
        const parsed = JSON.parse(raw) as {
          builderVersion?: number;
          pages?: Record<string, TemplateBuilderPage>;
        };
        const home =
          parsed.pages?.home ??
          (parsed.pages ? Object.values(parsed.pages)[0] : null);
        if (parsed.builderVersion === 2 && home?.blocks?.length) {
          onUseDesign?.(clonePageSnapshot({ ...home, id: home.id || "home" }));
          toast({
            title: "Blocks design applied",
            description: "Review the preview, then Save to publish.",
          });
          setOpen(false);
          return;
        }
      } catch {
        /* treat as HTML below */
      }
    }
    onPasteHtml?.(raw);
    toast({
      title: "HTML applied",
      description: "Switched to Advanced HTML mode. Review, then Save.",
    });
    setOpen(false);
  }, [returnedHtml, onPasteHtml, onUseDesign, toast]);

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className={cn("h-9 gap-1.5", triggerClassName)}
        >
          <Sparkles className="h-4 w-4 text-orange-600" />
          {triggerLabel}
        </Button>
      </DialogTrigger>
      <DialogContent className="flex max-h-[92dvh] w-[calc(100vw-1.5rem)] max-w-5xl min-w-0 flex-col gap-3 overflow-hidden p-4 sm:p-6">
        <DialogHeader className="min-w-0 shrink-0 pr-8 text-left">
          <DialogTitle className="text-xl leading-tight text-appointza-navy sm:text-2xl">
            Describe your website
          </DialogTitle>
          <DialogDescription className="text-sm leading-relaxed sm:text-base">
            Generate a draft with live services, hours, and booking buttons. Nothing goes live until
            you click Use this design and Save.
          </DialogDescription>
        </DialogHeader>

        <div className="grid min-h-0 flex-1 gap-3 overflow-hidden lg:grid-cols-2">
          <div className="flex min-h-0 flex-col gap-3 overflow-y-auto">
            <div className="space-y-1.5">
              <Label htmlFor="ai-site-desc" className="text-sm text-stone-700">
                What should the site say?
              </Label>
              <Textarea
                id="ai-site-desc"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder="e.g. Warm spa for weekend pampering · family resort with rooms · clinic with clear pricing"
                rows={4}
                className="rounded-xl border-stone-200 bg-white text-sm"
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="ai-site-theme" className="text-sm text-stone-700">
                Theme / colours (optional)
              </Label>
              <Input
                id="ai-site-theme"
                value={theme}
                onChange={(e) => setTheme(e.target.value)}
                placeholder="e.g. soft coral spa, modern clinic blues"
                className="h-10 rounded-xl border-stone-200 bg-white"
              />
            </div>
            <div className="flex flex-wrap gap-2">
              {AI_SITE_CHIPS.map((chip) => {
                const active = selectedChips.includes(chip.id);
                return (
                  <button
                    key={chip.id}
                    type="button"
                    onClick={() => handleChip(chip.id)}
                    className={cn(
                      "rounded-full border px-3 py-1.5 text-xs font-semibold transition",
                      active
                        ? "border-orange-300 bg-orange-50 text-orange-800"
                        : "border-stone-200 bg-white text-stone-600 hover:border-stone-300",
                    )}
                  >
                    {chip.label}
                  </button>
                );
              })}
            </div>
            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                className="min-h-11 flex-1 bg-orange-600 text-white hover:bg-orange-700"
                onClick={handleGenerate}
                disabled={isGenerating}
              >
                <Sparkles className="mr-2 h-4 w-4" />
                {isGenerating ? "Generating…" : draftPage ? "Try again" : "Generate"}
              </Button>
              <Button
                type="button"
                variant="outline"
                className="min-h-11 flex-1"
                disabled={!draftPage}
                onClick={handleUseDesign}
              >
                Use this design
              </Button>
            </div>
            {history.length > 0 ? (
              <div className="rounded-xl border border-stone-200 bg-stone-50 p-3">
                <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-stone-500">
                  Version history
                </p>
                <div className="space-y-1.5">
                  {history.map((item, index) => (
                    <button
                      key={`${item.id}-${index}`}
                      type="button"
                      className="flex w-full items-center justify-between rounded-lg border border-stone-200 bg-white px-3 py-2 text-left text-sm hover:bg-stone-50"
                      onClick={() => handleRestore(index)}
                    >
                      <span className="truncate">{item.name || `Version ${history.length - index}`}</span>
                      <span className="inline-flex items-center gap-1 text-xs font-semibold text-blue-700">
                        <RotateCcw className="h-3.5 w-3.5" />
                        Restore
                      </span>
                    </button>
                  ))}
                </div>
              </div>
            ) : null}

            <button
              type="button"
              className="text-left text-xs font-semibold text-stone-500 underline-offset-2 hover:underline"
              onClick={() => setShowAdvanced((v) => !v)}
            >
              {showAdvanced ? "Hide Grok / external AI prompt" : "Use Grok AI prompt (copy → paste HTML)"}
            </button>

            {showAdvanced ? (
              <div className="space-y-3 rounded-xl border border-orange-200 bg-orange-50/60 p-3">
                <div>
                  <p className="text-sm font-semibold text-appointza-navy">Grok flow</p>
                  <ol className="mt-1.5 list-decimal space-y-1 pl-4 text-[12px] text-stone-700">
                    <li>Copy the prompt below (or tap Open Grok — copies first).</li>
                    <li>Paste it into Grok and ask it to return full HTML.</li>
                    <li>Paste Grok’s HTML into step 3, then Apply.</li>
                  </ol>
                </div>

                <div className="flex shrink-0 gap-1 rounded-lg border border-stone-200 bg-stone-100 p-1">
                  {(
                    [
                      { id: "html" as const, label: "1. HTML prompt (recommended)" },
                      { id: "blocks" as const, label: "Blocks JSON prompt" },
                    ] as const
                  ).map((tab) => (
                    <button
                      key={tab.id}
                      type="button"
                      onClick={() => setPromptMode(tab.id)}
                      className={cn(
                        "flex-1 rounded-md px-2 py-2 text-[11px] font-semibold transition sm:text-sm",
                        promptMode === tab.id
                          ? "bg-white text-appointza-navy shadow-sm"
                          : "text-stone-500 hover:text-stone-800",
                      )}
                    >
                      {tab.label}
                    </button>
                  ))}
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="ai-external-prompt" className="text-xs text-stone-600">
                    Step 1 — Prompt (editable before copy)
                  </Label>
                  <Textarea
                    id="ai-external-prompt"
                    ref={promptTextareaRef}
                    readOnly
                    value={aiPromptText}
                    onFocus={(e) => e.currentTarget.select()}
                    rows={8}
                    className="rounded-lg border-stone-200 bg-white font-mono text-[11px] text-stone-700"
                  />
                </div>

                <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                  <Button type="button" variant="outline" className="w-full" onClick={() => void handleCopy()}>
                    <Copy className="mr-2 h-4 w-4" />
                    Copy prompt
                  </Button>
                  <Button
                    type="button"
                    className="w-full bg-stone-900 text-white hover:bg-stone-800"
                    onClick={() => void handleOpenGrok()}
                  >
                    <ExternalLink className="mr-2 h-4 w-4" />
                    Open Grok
                  </Button>
                </div>
                <p className="text-[11px] text-stone-500">
                  Opens{" "}
                  <a
                    href={GROK_CHAT_URL}
                    target="_blank"
                    rel="noreferrer"
                    className="font-medium text-appointza-navy underline"
                  >
                    grok.com
                  </a>{" "}
                  and copies the prompt so you can paste it there.
                </p>

                <div className="space-y-1.5 border-t border-orange-200/80 pt-3">
                  <Label htmlFor="ai-returned-html" className="text-xs text-stone-600">
                    Step 3 — Paste HTML from Grok here
                  </Label>
                  <Textarea
                    id="ai-returned-html"
                    value={returnedHtml}
                    onChange={(e) => setReturnedHtml(e.target.value)}
                    placeholder="Paste the full HTML (or blocks JSON) that Grok returns…"
                    rows={6}
                    className="rounded-lg border-stone-200 bg-white font-mono text-[11px] text-stone-700"
                  />
                  <Button
                    type="button"
                    className="w-full bg-orange-600 text-white hover:bg-orange-700"
                    onClick={handleApplyReturnedHtml}
                    disabled={!returnedHtml.trim()}
                  >
                    Apply HTML to template builder
                  </Button>
                </div>
              </div>
            ) : null}
          </div>

          <div className="flex min-h-[40vh] flex-col overflow-hidden rounded-xl border border-stone-200 bg-white lg:min-h-0">
            <div className="border-b border-stone-100 px-3 py-2 text-sm font-semibold text-appointza-navy">
              Preview
            </div>
            {previewHtml ? (
              <iframe
                title="AI design preview"
                srcDoc={previewHtml}
                className="min-h-0 flex-1 w-full border-0 bg-white"
                sandbox="allow-same-origin"
              />
            ) : (
              <div className="flex flex-1 items-center justify-center px-6 text-center text-sm text-stone-500">
                Generate a design to see a side-by-side preview here.
              </div>
            )}
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
