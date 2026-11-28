import { useEffect, useState } from "react";
import { format } from "date-fns";
import { CheckCircle2, KeyRound, Loader2, Mail, Reply, ShieldCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import type {
  EmailConnectionStatusDto,
  EmailMessageDto,
} from "@/models/emailCampaign.model";
import { EmailCampaignService } from "@/services/emailCampaign.service";
import { OrganisationCommunicationIntegrationService } from "@/services/organisationCommunicationIntegration.service";
import { applyProviderSmtpDefaults } from "@/utils/emailIntegration.util";

const campaignApi = new EmailCampaignService();
const integrationApi = new OrganisationCommunicationIntegrationService();

const PROVIDERS = [
  { value: "gmail", label: "Gmail (App name & 16-char code)" },
  { value: "google_workspace", label: "Google Workspace (App password)" },
  { value: "microsoft365", label: "Microsoft 365 / Outlook" },
  { value: "smtp", label: "Custom SMTP" },
] as const;

export function normalizeAppPasswordInput(provider: string, raw: string): string {
  const trimmed = raw.trim();
  if (!trimmed) return "";
  if (provider === "gmail" || provider === "google_workspace") {
    return trimmed.replace(/\s+/g, "");
  }
  return trimmed;
}

interface EmailAppConnectCardProps {
  orgId: number;
  status: EmailConnectionStatusDto | null;
  expanded: boolean;
  onToggleExpand: () => void;
  onSaved: () => Promise<void> | void;
}

export function EmailAppConnectCard({
  orgId,
  status,
  expanded,
  onToggleExpand,
  onSaved,
}: EmailAppConnectCardProps) {
  const [provider, setProvider] = useState(status?.email_provider || "gmail");
  const [appName, setAppName] = useState(status?.connection_name || "Appointza");
  const [emailAddress, setEmailAddress] = useState(status?.email_address || "");
  const [senderName, setSenderName] = useState(status?.sender_name || "");
  const [appCode, setAppCode] = useState("");
  const [smtpHost, setSmtpHost] = useState(status?.smtp_host || "");
  const [smtpPort, setSmtpPort] = useState(status?.smtp_port || 587);
  const [saving, setSaving] = useState(false);
  const [verifying, setVerifying] = useState(false);
  const [banner, setBanner] = useState<{ kind: "ok" | "err"; text: string } | null>(null);

  useEffect(() => {
    if (!status) return;
    if (status.email_provider) setProvider(status.email_provider);
    if (status.connection_name) setAppName(status.connection_name);
    if (status.email_address) setEmailAddress(status.email_address);
    if (status.sender_name) setSenderName(status.sender_name);
    if (status.smtp_host) setSmtpHost(status.smtp_host);
    if (status.smtp_port) setSmtpPort(status.smtp_port);
  }, [status]);

  const handleSaveAndVerify = async () => {
    const cleanEmail = emailAddress.trim();
    const cleanAppName = appName.trim() || "Appointza";
    const cleanCode = normalizeAppPasswordInput(provider, appCode);
    if (!cleanEmail) {
      setBanner({ kind: "err", text: "Enter your sender email address." });
      return;
    }
    if (provider === "smtp" && !smtpHost.trim()) {
      setBanner({ kind: "err", text: "Enter your custom SMTP server host." });
      return;
    }
    if (!cleanCode && !status?.has_smtp_password) {
      setBanner({ kind: "err", text: "Enter the 16-character App password / code generated for your App name." });
      return;
    }

    setSaving(true);
    setBanner(null);
    try {
      const defaults = applyProviderSmtpDefaults(provider, {
        smtp_host: smtpHost.trim(),
        smtp_port: Number(smtpPort) || 587,
        smtp_tls_mode: "starttls",
        smtp_username: cleanEmail,
        email_address: cleanEmail,
      });
      await integrationApi.upsertEmail({
        id: status?.integration_id ? status.integration_id : undefined,
        organisation_id: orgId,
        connection_name: cleanAppName,
        status: "connected",
        email_provider: provider,
        email_address: cleanEmail,
        sender_name: senderName.trim() || cleanAppName,
        reply_to: status?.reply_to || cleanEmail,
        smtp_host: defaults.smtp_host,
        smtp_port: defaults.smtp_port,
        smtp_tls_mode: defaults.smtp_tls_mode,
        smtp_username: defaults.smtp_username,
        smtp_password: cleanCode || undefined,
      });
      setAppCode("");
      const verified = await campaignApi.verifyConnection().catch((err: unknown) => ({
        success: false,
        smtp_ok: false,
        imap_ok: false,
        message: err instanceof Error ? err.message : "Saved, but verification failed.",
      }));
      setBanner({
        kind: verified.success ? "ok" : "err",
        text: verified.message,
      });
      await onSaved();
    } catch (err: unknown) {
      setBanner({
        kind: "err",
        text: err instanceof Error ? err.message : "Could not save email credentials.",
      });
    } finally {
      setSaving(false);
    }
  };

  const handleVerifyOnly = async () => {
    setVerifying(true);
    setBanner(null);
    try {
      const res = await campaignApi.verifyConnection();
      setBanner({ kind: res.success ? "ok" : "err", text: res.message });
    } catch (err: unknown) {
      setBanner({
        kind: "err",
        text: err instanceof Error ? err.message : "Verification failed.",
      });
    } finally {
      setVerifying(false);
    }
  };

  return (
    <div className="rounded-xl border border-stone-200 bg-white p-4 shadow-sm sm:p-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2.5">
          <div className="flex h-9 w-9 items-center justify-center rounded-lg bg-appointza-primary/10 text-appointza-primary">
            <KeyRound className="h-4 w-4" aria-hidden />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-sm font-semibold text-appointza-navy">
                Email app connection (App name &amp; code)
              </h2>
              {status?.connected ? (
                <span className="inline-flex items-center gap-1 rounded-full bg-emerald-50 px-2 py-0.5 text-[11px] font-medium text-emerald-700">
                  <CheckCircle2 className="h-3 w-3" aria-hidden />
                  Connected · {status.connection_name || "Appointza"}
                </span>
              ) : (
                <span className="rounded-full bg-amber-50 px-2 py-0.5 text-[11px] font-medium text-amber-800">
                  Not connected
                </span>
              )}
            </div>
            <p className="text-xs text-stone-500">
              {status?.connected
                ? `Sending & syncing replies via ${status.email_address}`
                : "Create an App password in your email security settings using an App name (e.g. Appointza), then paste the generated code here."}
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          {status?.connected ? (
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={verifying}
              onClick={() => void handleVerifyOnly()}
            >
              {verifying ? (
                <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" aria-hidden />
              ) : (
                <ShieldCheck className="mr-1.5 h-3.5 w-3.5" aria-hidden />
              )}
              Verify
            </Button>
          ) : null}
          <Button type="button" size="sm" variant="outline" onClick={onToggleExpand}>
            {expanded ? "Hide setup" : status?.connected ? "Update app code" : "Connect email"}
          </Button>
        </div>
      </div>

      {banner ? (
        <p
          className={
            banner.kind === "ok"
              ? "mt-3 rounded-lg border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs text-emerald-800"
              : "mt-3 rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-xs text-red-700"
          }
        >
          {banner.text}
        </p>
      ) : null}

      {expanded ? (
        <div className="mt-4 grid gap-3 border-t border-stone-100 pt-4 sm:grid-cols-2">
          <div>
            <Label htmlFor="crm-email-provider" className="text-xs">
              Email provider
            </Label>
            <select
              id="crm-email-provider"
              value={provider}
              onChange={(e) => setProvider(e.target.value)}
              className="mt-1 h-9 w-full rounded-md border border-stone-200 bg-white px-2.5 text-sm text-appointza-navy focus:border-appointza-primary focus:outline-none"
            >
              {PROVIDERS.map((p) => (
                <option key={p.value} value={p.value}>
                  {p.label}
                </option>
              ))}
            </select>
          </div>
          <div>
            <Label htmlFor="crm-email-app-name" className="text-xs">
              App name
            </Label>
            <Input
              id="crm-email-app-name"
              placeholder="Appointza"
              value={appName}
              onChange={(e) => setAppName(e.target.value)}
              className="mt-1"
            />
          </div>
          <div>
            <Label htmlFor="crm-email-address" className="text-xs">
              Email address
            </Label>
            <Input
              id="crm-email-address"
              type="email"
              placeholder="hello@yourbusiness.com"
              value={emailAddress}
              onChange={(e) => setEmailAddress(e.target.value)}
              className="mt-1"
            />
          </div>
          <div>
            <Label htmlFor="crm-email-app-code" className="text-xs">
              App password / code
              {status?.has_smtp_password ? " (leave blank to keep existing)" : ""}
            </Label>
            <Input
              id="crm-email-app-code"
              type="password"
              autoComplete="new-password"
              placeholder={status?.has_smtp_password ? "•••••••• (stored encrypted)" : "xxxx xxxx xxxx xxxx"}
              value={appCode}
              onChange={(e) => setAppCode(e.target.value)}
              className="mt-1"
            />
          </div>
          <div>
            <Label htmlFor="crm-email-sender-name" className="text-xs">
              Sender display name (optional)
            </Label>
            <Input
              id="crm-email-sender-name"
              placeholder="Appointza Desk"
              value={senderName}
              onChange={(e) => setSenderName(e.target.value)}
              className="mt-1"
            />
          </div>
          {provider === "smtp" ? (
            <>
              <div>
                <Label htmlFor="crm-email-smtp-host" className="text-xs">
                  SMTP host
                </Label>
                <Input
                  id="crm-email-smtp-host"
                  placeholder="smtp.yourdomain.com"
                  value={smtpHost}
                  onChange={(e) => setSmtpHost(e.target.value)}
                  className="mt-1"
                />
              </div>
              <div>
                <Label htmlFor="crm-email-smtp-port" className="text-xs">
                  SMTP port
                </Label>
                <Input
                  id="crm-email-smtp-port"
                  type="number"
                  value={smtpPort}
                  onChange={(e) => setSmtpPort(Number(e.target.value) || 587)}
                  className="mt-1"
                />
              </div>
            </>
          ) : null}
          <div className="flex items-end justify-end">
            <Button type="button" disabled={saving} onClick={() => void handleSaveAndVerify()}>
              {saving ? <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" aria-hidden /> : null}
              Save &amp; verify connection
            </Button>
          </div>
        </div>
      ) : null}
    </div>
  );
}

interface EmailMessageReaderDialogProps {
  message: EmailMessageDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onReplySent: (sent: EmailMessageDto) => void;
}

export function EmailMessageReaderDialog({
  message,
  open,
  onOpenChange,
  onReplySent,
}: EmailMessageReaderDialogProps) {
  const [replyText, setReplyText] = useState("");
  const [replySubject, setReplySubject] = useState("");
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!message) return;
    const baseSubj = message.subject?.trim() || "Your message";
    setReplySubject(baseSubj.toLowerCase().startsWith("re:") ? baseSubj : `Re: ${baseSubj}`);
    setReplyText("");
    setError(null);
  }, [message]);

  const replyTarget =
    message?.direction === "outbound" ? message.to_address : message?.from_address || "";

  const handleReply = async () => {
    if (!message || !replyText.trim() || sending) return;
    setSending(true);
    setError(null);
    try {
      const sent = await campaignApi.replyToMessage({
        message_id: message.id,
        to_email: replyTarget,
        subject: replySubject.trim(),
        body_text: replyText.trim(),
      });
      setReplyText("");
      onReplySent(sent);
      onOpenChange(false);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Could not send reply.");
    } finally {
      setSending(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2 pr-6 text-base text-appointza-navy">
            <Mail className="h-4 w-4 shrink-0 text-appointza-primary" aria-hidden />
            <span className="truncate">{message?.subject || "(no subject)"}</span>
          </DialogTitle>
          <DialogDescription className="text-xs text-stone-500">
            {message?.direction === "outbound"
              ? `To ${message.to_address}`
              : `From ${message?.from_address || "unknown sender"}`}
            {message?.received_at
              ? ` · ${format(new Date(message.received_at), "dd MMM yyyy HH:mm")}`
              : ""}
          </DialogDescription>
        </DialogHeader>

        <div className="rounded-lg border border-stone-200 bg-stone-50 p-3.5 text-sm leading-relaxed text-appointza-navy">
          <p className="max-h-64 overflow-y-auto whitespace-pre-wrap break-words">
            {(message?.body_text || message?.body_preview || "").trim() || "(empty message body)"}
          </p>
        </div>

        <div className="space-y-2.5 border-t border-stone-100 pt-3">
          <div className="flex items-center justify-between text-xs text-stone-500">
            <span className="inline-flex items-center gap-1.5 font-medium text-appointza-navy">
              <Reply className="h-3.5 w-3.5" aria-hidden />
              Reply to {replyTarget || "sender"}
            </span>
          </div>
          <Input
            aria-label="Reply subject"
            value={replySubject}
            onChange={(e) => setReplySubject(e.target.value)}
            placeholder="Re: Subject"
          />
          <Textarea
            aria-label="Reply message"
            rows={4}
            placeholder="Write your reply…"
            value={replyText}
            onChange={(e) => setReplyText(e.target.value)}
          />
          {error ? <p className="text-xs text-red-600">{error}</p> : null}
        </div>

        <DialogFooter>
          <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>
            Close
          </Button>
          <Button
            type="button"
            disabled={sending || !replyText.trim() || !replyTarget}
            onClick={() => void handleReply()}
          >
            {sending ? <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" aria-hidden /> : null}
            Send reply
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
