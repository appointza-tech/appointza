import { useState } from "react";
import { Link } from "react-router-dom";
import Header from "@/components/layout/Header";
import Footer from "@/components/layout/Footer";
import { Seo } from "@/components/Seo";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { Loader2, Mail, ShieldAlert } from "lucide-react";
import { environment } from "@/utils/environment";
import { getAuthHeaders } from "@/utils/authSession.util";
import { useAuth } from "@/contexts/AuthContext";

const SUPPORT_EMAIL = "developer@appointza.com";
const DELETION_SUBJECT = "Appointza Account Deletion Request";

type DeletionFormData = {
  name: string;
  email: string;
  phone: string;
  message: string;
};

/**
 * Public account-deletion page required by Google Play
 * (Data safety / account deletion URL: https://appointza.com/delete-account).
 */
const DeleteAccount = () => {
  const { toast } = useToast();
  const { user } = useAuth();
  const [formData, setFormData] = useState<DeletionFormData>({
    name: "",
    email: "",
    phone: "",
    message: "",
  });
  const [isLoading, setIsLoading] = useState(false);

  const handleChange = (field: keyof DeletionFormData, value: string) => {
    setFormData((prev) => ({ ...prev, [field]: value }));
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setIsLoading(true);

    try {
      const headers: Record<string, string> = {
        "Content-Type": "application/json",
        ...getAuthHeaders(),
      };

      const response = await fetch(`${environment.baseurl}/api/contact`, {
        method: "POST",
        headers,
        body: JSON.stringify({
          name: formData.name.trim(),
          email: formData.email.trim(),
          phone: formData.phone.trim() || "",
          subject: "account_deletion",
          message: [
            DELETION_SUBJECT,
            "",
            formData.message.trim() || "Please delete my Appointza account and associated personal data.",
            "",
            `Account email: ${formData.email.trim()}`,
            formData.phone.trim() ? `Mobile: ${formData.phone.trim()}` : null,
          ]
            .filter(Boolean)
            .join("\n"),
          organisation_id: user?.organisationid ?? 0,
        }),
      });

      const result = await response.json().catch(() => ({}));

      if (response.ok && result.success) {
        toast({
          title: "Deletion request submitted",
          description:
            result.message ||
            "We received your request. We will process account deletion within 7 business days and email you when it is complete.",
        });
        setFormData({ name: "", email: "", phone: "", message: "" });
      } else {
        throw new Error(result.message || "Failed to submit deletion request");
      }
    } catch (error) {
      toast({
        title: "Could not submit request",
        description:
          error instanceof Error
            ? `${error.message} You can also email ${SUPPORT_EMAIL} with subject “${DELETION_SUBJECT}".`
            : `Please email ${SUPPORT_EMAIL} with subject “${DELETION_SUBJECT}".`,
        variant: "destructive",
      });
    } finally {
      setIsLoading(false);
    }
  };

  const mailtoHref = `mailto:${SUPPORT_EMAIL}?subject=${encodeURIComponent(DELETION_SUBJECT)}&body=${encodeURIComponent(
    "Please delete my Appointza account.\n\nAccount email / mobile:\n\nAdditional details:\n",
  )}`;

  return (
    <div className="min-h-screen bg-gray-50">
      <Seo
        title="Delete Account"
        description="Request deletion of your Appointza account and personal data."
        canonical="https://appointza.com/delete-account"
      />

      <Header />

      <main className="px-4 pb-16 pt-24">
        <div className="container mx-auto max-w-4xl">
          <div className="mb-10 text-center">
            <h1 className="mb-3 text-3xl font-bold text-appointza-navy md:text-4xl">
              Delete your Appointza account
            </h1>
            <p className="mx-auto max-w-2xl text-lg text-gray-600">
              Use this page to request permanent deletion of your Appointza customer or business
              account and the personal data associated with it.
            </p>
          </div>

          <div className="mb-8 rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-950">
            <div className="flex gap-3">
              <ShieldAlert className="mt-0.5 h-5 w-5 shrink-0" aria-hidden />
              <div>
                <p className="font-semibold">Deletion is permanent</p>
                <p className="mt-1">
                  Once completed, you will no longer be able to sign in, and booking history,
                  profile details, and related personal data tied to your account will be removed
                  as described below.
                </p>
              </div>
            </div>
          </div>

          <div className="grid grid-cols-1 gap-8 lg:grid-cols-2">
            <Card className="shadow-lg">
              <CardHeader>
                <CardTitle>Request deletion</CardTitle>
                <CardDescription>
                  Submit this form, or email{" "}
                  <a className="font-medium text-appointza-teal underline" href={mailtoHref}>
                    {SUPPORT_EMAIL}
                  </a>{" "}
                  with the subject “{DELETION_SUBJECT}”.
                </CardDescription>
              </CardHeader>
              <CardContent>
                <form onSubmit={handleSubmit} className="space-y-4">
                  <div className="space-y-2">
                    <Label htmlFor="name">Full name *</Label>
                    <Input
                      id="name"
                      value={formData.name}
                      onChange={(e) => handleChange("name", e.target.value)}
                      placeholder="Name on the account"
                      required
                      autoComplete="name"
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="email">Account email *</Label>
                    <Input
                      id="email"
                      type="email"
                      value={formData.email}
                      onChange={(e) => handleChange("email", e.target.value)}
                      placeholder="Email used to sign in"
                      required
                      autoComplete="email"
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="phone">Account mobile</Label>
                    <Input
                      id="phone"
                      type="tel"
                      value={formData.phone}
                      onChange={(e) => handleChange("phone", e.target.value)}
                      placeholder="Mobile number on the account (if any)"
                      autoComplete="tel"
                    />
                  </div>
                  <div className="space-y-2">
                    <Label htmlFor="message">Additional details</Label>
                    <Textarea
                      id="message"
                      value={formData.message}
                      onChange={(e) => handleChange("message", e.target.value)}
                      placeholder="Optional: organisation name, app package, or other details that help us locate your account"
                      className="min-h-[110px]"
                    />
                  </div>
                  <Button
                    type="submit"
                    className="w-full bg-appointza-teal hover:bg-appointza-teal/90"
                    disabled={isLoading}
                  >
                    {isLoading ? (
                      <>
                        <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                        Submitting…
                      </>
                    ) : (
                      "Submit deletion request"
                    )}
                  </Button>
                  <a
                    href={mailtoHref}
                    className="inline-flex w-full items-center justify-center gap-2 text-sm text-gray-600 underline hover:text-appointza-navy"
                  >
                    <Mail className="h-4 w-4" aria-hidden />
                    Or email us instead
                  </a>
                </form>
              </CardContent>
            </Card>

            <div className="space-y-6">
              <Card className="shadow-lg">
                <CardHeader>
                  <CardTitle>How to delete in the app</CardTitle>
                </CardHeader>
                <CardContent className="space-y-3 text-sm text-gray-700">
                  <ol className="list-decimal space-y-2 pl-5">
                    <li>Open the Appointza app and sign in.</li>
                    <li>Go to Profile / Account.</li>
                    <li>Choose Delete account (or Delete organisation for business owners).</li>
                    <li>Confirm with the OTP sent to your registered mobile number.</li>
                  </ol>
                  <p>
                    Prefer the web app? Sign in at{" "}
                    <Link to="/login" className="font-medium text-appointza-teal underline">
                      appointza.com/login
                    </Link>
                    , open Profile, and use the same deletion flow.
                  </p>
                </CardContent>
              </Card>

              <Card className="shadow-lg">
                <CardHeader>
                  <CardTitle>What is deleted</CardTitle>
                </CardHeader>
                <CardContent className="space-y-3 text-sm text-gray-700">
                  <ul className="list-disc space-y-1 pl-5">
                    <li>Account profile (name, email, mobile, profile photo)</li>
                    <li>Sign-in credentials and session tokens for that account</li>
                    <li>Customer booking history and related personal booking details</li>
                    <li>Push-notification tokens linked to the account</li>
                    <li>
                      For organisation owners who delete the organisation: organisation profile,
                      locations, staff links, and business content controlled by that account
                    </li>
                  </ul>
                </CardContent>
              </Card>

              <Card className="shadow-lg">
                <CardHeader>
                  <CardTitle>What may be retained</CardTitle>
                </CardHeader>
                <CardContent className="space-y-3 text-sm text-gray-700">
                  <p>
                    We may retain limited information only where required for security, fraud
                    prevention, dispute resolution, tax/accounting, or other legal obligations
                    (for example payment transaction records required by law). Retained records
                    are kept only as long as those obligations apply, then deleted or anonymised.
                  </p>
                  <p>
                    <strong>Timeline:</strong> In-app deletions take effect immediately after OTP
                    confirmation. Email/web requests are processed within <strong>7 business days</strong>
                    . You will receive a confirmation email when deletion is complete.
                  </p>
                  <p>
                    Privacy policy:{" "}
                    <Link to="/privacy" className="font-medium text-appointza-teal underline">
                      appointza.com/privacy
                    </Link>
                  </p>
                </CardContent>
              </Card>
            </div>
          </div>
        </div>
      </main>

      <Footer />
    </div>
  );
};

export default DeleteAccount;
