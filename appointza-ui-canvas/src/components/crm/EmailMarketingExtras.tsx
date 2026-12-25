import { useEffect, useState } from "react";
import { format } from "date-fns";
import { Loader2, Mail, Reply } from "lucide-react";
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

import { Textarea } from "@/components/ui/textarea";
import type {
  EmailMessageDto,
} from "@/models/emailCampaign.model";
import { EmailCampaignService } from "@/services/emailCampaign.service";

const campaignApi = new EmailCampaignService();

export function normalizeAppPasswordInput(provider: string, raw: string): string {
  const trimmed = raw.trim();
  if (!trimmed) return "";
  if (provider === "gmail" || provider === "google_workspace") {
    return trimmed.replace(/\s+/g, "");
  }
  return trimmed;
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
