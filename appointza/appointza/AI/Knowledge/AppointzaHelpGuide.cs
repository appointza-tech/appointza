using System.Text;

namespace appointza.AI.Knowledge
{
    public sealed class AppointzaHelpTopic
    {
        public string ModuleName { get; init; } = "";
        public string ScreenId { get; init; } = "";
        public string ScreenLabel { get; init; } = "";
        public string Route { get; init; } = "";
        public string[] Keywords { get; init; } = Array.Empty<string>();
        public string Guidance { get; init; } = "";
    }

    public sealed class AppointzaHelpMatch
    {
        public AppointzaHelpTopic? Topic { get; init; }
        public bool IsHelpOrIssueQuery { get; init; }
        public bool IsEscalation { get; init; }
    }

    /// <summary>
    /// Built-in support &amp; how-to knowledge across all Appointza organisation modules.
    /// Used both to ground the LLM prompt and to give reliable offline help before escalating to a ticket.
    /// </summary>
    public static class AppointzaHelpGuide
    {
        private static readonly List<AppointzaHelpTopic> Topics = new()
        {
            new AppointzaHelpTopic
            {
                ModuleName = "Bookings / Appointments",
                ScreenId = "bookings",
                ScreenLabel = "Bookings",
                Route = "/organization/appointments",
                Keywords = new[]
                {
                    "booking", "bookings", "appointment", "appointments", "reschedule",
                    "cancel booking", "walk-in", "walkin", "on-spot", "on spot",
                    "event booking", "check-in", "checkin", "slot", "calendar"
                },
                Guidance =
                    "Bookings / Appointments: Open Bookings (/organization/appointments) to filter upcoming or past visits by date/status, assign staff, or open an Appointment Record for notes and uploads. For walk-ins use Customers -> On-spot registration, and for dated sessions use Event bookings."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Rooms / Hospitality",
                ScreenId = "hospitality",
                ScreenLabel = "Hospitality",
                Route = "/organization/hospitality",
                Keywords = new[]
                {
                    "room", "rooms", "hospitality", "stay", "stays", "hotel",
                    "check in", "checkout", "check-out", "occupancy", "housekeeping"
                },
                Guidance =
                    "Rooms / Hospitality: Open Hospitality (/organization/hospitality) to define rooms, inspect live Room Status, and manage guest check-in/check-out. You can also ask me \"available rooms tomorrow\" or \"create room 101\"."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Services / Catalogue",
                ScreenId = "services",
                ScreenLabel = "Services",
                Route = "/organization/services",
                Keywords = new[]
                {
                    "service", "services", "catalogue", "catalog", "price", "pricing",
                    "duration", "combo", "event", "events", "workshop", "class", "classes"
                },
                Guidance =
                    "Services / Catalogue: Open Services (/organization/services) to add or edit services (name, duration, regular/weekday/weekend pricing, location scope) or switch to Events to manage capacity-limited events and classes."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "CRM / WhatsApp",
                ScreenId = "crm",
                ScreenLabel = "CRM",
                Route = "/organization/crm",
                Keywords = new[]
                {
                    "whatsapp", "crm", "inbox", "campaign", "campaigns", "automation",
                    "automations", "webhook", "meta", "message", "messages", "lead", "leads", "enquiry"
                },
                Guidance =
                    "CRM / WhatsApp: Open CRM (/organization/crm) for the unified WhatsApp inbox, approved templates, campaigns, and automations. Configure your Meta WhatsApp Cloud API credentials under Settings -> WhatsApp integration, and track form enquiries in Leads."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Templates / Website",
                ScreenId = "templates",
                ScreenLabel = "Templates",
                Route = "/organization/templates",
                Keywords = new[]
                {
                    "template", "templates", "template builder", "website", "microsite",
                    "subdomain", "custom domain", "customurl", "booking link", "public page", "html"
                },
                Guidance =
                    "Templates / Website: Open Templates (/organization/templates) to pick a public booking page template, customize it in Template Builder, or copy your shareable booking URL. Set your subdomain slug under Custom Domain."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Staff",
                ScreenId = "staff",
                ScreenLabel = "Staff",
                Route = "/organization/staff",
                Keywords = new[]
                {
                    "staff", "employee", "employees", "team", "invite", "permission",
                    "permissions", "role", "roles", "access"
                },
                Guidance =
                    "Staff: Open Staff (/organization/staff) and tap Add staff to look up a user by mobile number, assign them to a branch location, and toggle module permissions (Dashboard, Appointments, Services, Clients, Hours, Staff, Locations, Templates, Payments)."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Payments / Billing",
                ScreenId = "payments",
                ScreenLabel = "Payment Settings",
                Route = "/organization/payment-settings",
                Keywords = new[]
                {
                    "payment", "payments", "razorpay", "billing", "subscription", "plan",
                    "wallet", "credits", "invoice", "refund", "upi", "gateway", "webhook"
                },
                Guidance =
                    "Payments / Billing: Open Payment Settings (/organization/payment-settings) to configure Razorpay keys, test mode, and webhooks for customer payments. View your SaaS plan and credit wallet under Profile -> Billing."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Profile / Settings",
                ScreenId = "profile",
                ScreenLabel = "Account & Settings",
                Route = "/organization/profile",
                Keywords = new[]
                {
                    "profile", "settings", "account", "timing", "hours", "business hours",
                    "holiday", "leave", "blackout", "location", "locations", "branch", "onboarding"
                },
                Guidance =
                    "Profile / Settings & Hours: Open Account & Settings (/organization/profile) for business details, locations, and preferences. Set weekly opening hours and slot durations in Timing (/organization/timing), and add holiday blackout dates there so closed days cannot be booked."
            },
            new AppointzaHelpTopic
            {
                ModuleName = "Reports",
                ScreenId = "reports",
                ScreenLabel = "Reports",
                Route = "/organization/reports",
                Keywords = new[]
                {
                    "report", "reports", "analytics", "export", "csv", "excel", "pdf", "revenue", "stats"
                },
                Guidance =
                    "Reports: Open Reports (/organization/reports) to view published operational and revenue reports, apply date/location filters, and export results to CSV, Excel, or PDF."
            }
        };

        private static readonly string[] EscalationPhrases =
        {
            "didn't help", "did not help", "not helpful", "didn't work", "did not work",
            "still not working", "still failing", "still broken", "not solved", "doesn't help",
            "does not help", "raise ticket", "raise a ticket", "create ticket", "support ticket",
            "contact support", "human support", "talk to support"
        };

        private static readonly string[] HelpOrIssueIndicators =
        {
            "how ", "how to", "help", "why ", "what is", "where ", "can i ", "cannot",
            "can't", "unable", "error", "failed", "failing", "not working", "doesn't work",
            "does not work", "won't", "issue", "problem", "bug", "stuck", "broken", "fix", "?"
        };

        public static IReadOnlyList<AppointzaHelpTopic> AllTopics => Topics;

        public static AppointzaHelpMatch FindHelp(string? message, string? currentScreenId = null)
        {
            var text = (message ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(text))
                return new AppointzaHelpMatch();

            var isEscalation = EscalationPhrases.Any(p => text.Contains(p, StringComparison.Ordinal));
            var isHelpOrIssue = isEscalation || HelpOrIssueIndicators.Any(p => text.Contains(p, StringComparison.Ordinal));

            AppointzaHelpTopic? best = null;
            var bestScore = 0;

            foreach (var topic in Topics)
            {
                var score = 0;
                foreach (var kw in topic.Keywords)
                {
                    if (text.Contains(kw, StringComparison.Ordinal))
                    {
                        score += kw.Contains(' ') ? 3 : 2;
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = topic;
                }
            }

            if (best == null && !string.IsNullOrWhiteSpace(currentScreenId))
            {
                best = FindByScreenId(currentScreenId);
            }

            return new AppointzaHelpMatch
            {
                Topic = best,
                IsHelpOrIssueQuery = isHelpOrIssue,
                IsEscalation = isEscalation
            };
        }

        public static AppointzaHelpTopic? FindByScreenId(string? screenId)
        {
            if (string.IsNullOrWhiteSpace(screenId)) return null;
            var normalized = screenId.Trim().ToLowerInvariant();
            if (normalized is "timing" or "locations") normalized = "profile";
            if (normalized is "leads") normalized = "crm";
            if (normalized is "clients") normalized = "bookings";

            return Topics.FirstOrDefault(t =>
                string.Equals(t.ScreenId, normalized, StringComparison.OrdinalIgnoreCase));
        }

        public static string BuildModuleReferenceSummary()
        {
            var sb = new StringBuilder();
            foreach (var topic in Topics)
            {
                sb.AppendLine($"- {topic.Guidance}");
            }
            return sb.ToString().Trim();
        }
    }
}
