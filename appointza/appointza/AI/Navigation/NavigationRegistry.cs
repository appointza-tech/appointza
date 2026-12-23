using appointza.AI.Models;

namespace appointza.AI.Navigation
{
    /// <summary>
    /// Trusted screen map. AI never invents routes — only screenIds from this registry.
    /// </summary>
    public static class NavigationRegistry
    {
        private static readonly List<AssistantScreenDefinition> Screens = new()
        {
            new()
            {
                ScreenId = "dashboard",
                Name = "Home / Dashboard",
                Description = "Organisation home dashboard",
                Route = "/organization/dashboard",
                Keywords = new[] { "home", "dashboard", "overview", "முகப்பு" },
                PermissionCode = "editandviewDashboard"
            },
            new()
            {
                ScreenId = "bookings",
                Name = "Bookings",
                Description = "Appointments and bookings",
                Route = "/organization/appointments",
                Keywords = new[] { "booking", "bookings", "appointment", "appointments", "calendar", "schedule", "புக்கிங்", "நியமனம்" },
                PermissionCode = "editandviewAppointments"
            },
            new()
            {
                ScreenId = "clients",
                Name = "Customers",
                Description = "Client and customer list",
                Route = "/organization/clients",
                Keywords = new[] { "client", "clients", "customer", "customers", "people", "வாடிக்கையாளர்", "வாடிக்கையாளர்கள்" },
                PermissionCode = "editandviewClients"
            },
            new()
            {
                ScreenId = "services",
                Name = "Services",
                Description = "Services and catalogue",
                Route = "/organization/services",
                Keywords = new[] { "service", "services", "catalogue", "catalog", "சேவை", "சேவைகள்" },
                PermissionCode = "editandviewCreateService"
            },
            new()
            {
                ScreenId = "crm",
                Name = "CRM",
                Description = "CRM workspace",
                Route = "/organization/crm",
                Keywords = new[] { "crm", "inbox", "whatsapp", "lead", "leads" },
                PermissionCode = "editandviewClients"
            },
            new()
            {
                ScreenId = "social",
                Name = "Social",
                Description = "Salespilot social accounts, composer, and content calendar",
                Route = "/organization/social/calendar",
                Keywords = new[] { "social", "salespilot", "facebook", "instagram", "linkedin", "post", "calendar" },
                PermissionCode = "editandviewSocial"
            },
            new()
            {
                ScreenId = "reports",
                Name = "Reports",
                Description = "Organisation reports",
                Route = "/organization/reports",
                Keywords = new[] { "report", "reports", "analytics", "sales" }
            },
            new()
            {
                ScreenId = "profile",
                Name = "Account & Settings",
                Description = "Profile and settings",
                Route = "/organization/profile",
                Keywords = new[] { "profile", "settings", "account", "அமைப்புகள்" }
            },
            new()
            {
                ScreenId = "staff",
                Name = "Staff",
                Description = "Staff management",
                Route = "/organization/staff",
                Keywords = new[] { "staff", "employee", "employees", "team", "ஊழியர்" }
            },
            new()
            {
                ScreenId = "assets",
                Name = "Assets",
                Description = "Media assets",
                Route = "/organization/assets",
                Keywords = new[] { "asset", "assets", "image", "images", "media" }
            },
            new()
            {
                ScreenId = "hospitality",
                Name = "Hospitality",
                Description = "Rooms and hospitality",
                Route = "/organization/hospitality",
                Keywords = new[] { "hospitality", "room", "rooms", "hotel" }
            },
            new()
            {
                ScreenId = "timing",
                Name = "Timing",
                Description = "Business hours",
                Route = "/organization/timing",
                Keywords = new[] { "timing", "hours", "open", "close", "நேரம்" }
            },
            new()
            {
                ScreenId = "leads",
                Name = "Leads",
                Description = "Enquiries and leads",
                Route = "/organization/leads",
                Keywords = new[] { "lead", "leads", "enquiry", "enquiries" },
                PermissionCode = "editandviewClients"
            },
            new()
            {
                ScreenId = "templates",
                Name = "Templates",
                Description = "Public booking templates and links",
                Route = "/organization/templates",
                Keywords = new[] { "template", "templates", "website", "microsite", "booking link" },
                PermissionCode = "editandviewTemplates"
            },
            new()
            {
                ScreenId = "payments",
                Name = "Payment Settings",
                Description = "Payment gateway and billing settings",
                Route = "/organization/payment-settings",
                Keywords = new[] { "payment", "payments", "razorpay", "gateway" },
                PermissionCode = "editandviewPaymentSettings"
            },
            new()
            {
                ScreenId = "locations",
                Name = "Locations",
                Description = "Business branches and locations",
                Route = "/organization/locations",
                Keywords = new[] { "location", "locations", "branch", "branches" },
                PermissionCode = "editandviewLocationManagement"
            },
        };

        public static IReadOnlyList<AssistantScreenDefinition> All => Screens;

        public static AssistantScreenDefinition? FindById(string screenId)
        {
            if (string.IsNullOrWhiteSpace(screenId)) return null;
            return Screens.FirstOrDefault(s =>
                string.Equals(s.ScreenId, screenId.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static AssistantScreenDefinition? MatchFromMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var text = message.Trim().ToLowerInvariant();

            // Prefer explicit navigation phrasing.
            var navHints = new[]
            {
                "open ", "go to ", "show ", "take me to ", "navigate to ",
                "திற", "காட்டு", "போ"
            };
            var startsWithExplicitNav = new[]
            {
                "open ", "go to ", "take me to ", "navigate to ", "திற", "போ"
            }.Any(h => text.StartsWith(h, StringComparison.Ordinal));
            var looksLikeNav = navHints.Any(h => text.Contains(h, StringComparison.Ordinal));

            // Help, how-to, and troubleshooting questions should be answered first rather than auto-navigated.
            var looksLikeSupportOrHelp = new[]
            {
                "how ", "how to", "help", "why ", "what ", "cannot", "can't", "unable",
                "error", "failed", "failing", "not working", "doesn't", "does not",
                "won't", "issue", "problem", "bug", "fix", "support", "ticket", "?"
            }.Any(h => text.Contains(h, StringComparison.Ordinal));
            if (looksLikeSupportOrHelp && !startsWithExplicitNav)
                return null;

            AssistantScreenDefinition? best = null;
            var bestScore = 0;

            foreach (var screen in Screens)
            {
                var score = 0;
                if (text.Contains(screen.ScreenId, StringComparison.OrdinalIgnoreCase))
                    score += 3;
                if (text.Contains(screen.Name.ToLowerInvariant(), StringComparison.Ordinal))
                    score += 3;
                foreach (var kw in screen.Keywords)
                {
                    if (string.IsNullOrWhiteSpace(kw)) continue;
                    if (text.Contains(kw.ToLowerInvariant(), StringComparison.Ordinal))
                        score += 2;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = screen;
                }
            }

            if (best == null) return null;
            // Require stronger match unless user clearly asked to navigate.
            if (looksLikeNav && bestScore >= 2) return best;
            if (!looksLikeNav && bestScore >= 4) return best;
            return null;
        }

        public static List<AssistantScreenDto> ToDtos()
        {
            return Screens.Select(s => new AssistantScreenDto
            {
                screenId = s.ScreenId,
                name = s.Name,
                description = s.Description,
                route = s.Route,
                keywords = s.Keywords.ToList()
            }).ToList();
        }
    }
}
