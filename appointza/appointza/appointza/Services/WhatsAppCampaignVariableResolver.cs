using System.Text.RegularExpressions;
using appointza.Models;

namespace appointza.Services
{
    /// <summary>
    /// Resolves campaign/template placeholders from CRM lead + booking context with required fallbacks.
    /// Never returns empty strings when a fallback is configured.
    /// </summary>
    public static class WhatsAppCampaignVariableResolver
    {
        private static readonly Regex PlaceholderRegex = new(@"\{\{(\d+)\}\}", RegexOptions.Compiled);

        public static readonly HashSet<string> AllowedFieldKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "customer_name",
            "lead_name",
            "owner_name",
            "business_name",
            "organisation_name",
            "booking_datetime",
            "service_name",
            "event_name",
            "booking_reference",
            "phone",
            "city",
            "area",
            "category",
            "website",
        };

        public static Dictionary<string, string> Resolve(
            IEnumerable<WhatsAppCampaignVariableMap> mappings,
            IReadOnlyDictionary<string, string>? fieldValues,
            string customerName = "",
            string phone = "",
            string organisationName = "")
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (fieldValues != null)
            {
                foreach (var kv in fieldValues)
                {
                    values[kv.Key] = kv.Value ?? "";
                }
            }

            values["customer_name"] = FirstNonEmpty(values.GetValueOrDefault("customer_name"), values.GetValueOrDefault("lead_name"), customerName);
            values["lead_name"] = FirstNonEmpty(values.GetValueOrDefault("lead_name"), values.GetValueOrDefault("customer_name"), customerName);
            values["organisation_name"] = FirstNonEmpty(values.GetValueOrDefault("organisation_name"), organisationName);
            values["phone"] = FirstNonEmpty(values.GetValueOrDefault("phone"), phone);

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in mappings ?? Array.Empty<WhatsAppCampaignVariableMap>())
            {
                var key = NormalizePlaceholder(m.placeholder);
                string value;
                if (string.Equals(m.source_type, "fixed", StringComparison.OrdinalIgnoreCase))
                {
                    value = m.fixed_value ?? "";
                }
                else
                {
                    var src = (m.source_key ?? "").Trim();
                    value = values.TryGetValue(src, out var v) ? v ?? "" : "";
                }

                if (string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(m.fallback_value))
                {
                    value = m.fallback_value;
                }

                // Meta rejects empty body params — force fallback-like placeholder if still empty and not allowed.
                if (string.IsNullOrWhiteSpace(value) && !m.allow_empty)
                {
                    value = string.IsNullOrWhiteSpace(m.fallback_value) ? "-" : m.fallback_value;
                }

                dict[key] = value ?? "";
            }

            return dict;
        }

        public static List<string> ValidateMappingsRequireFallback(
            IEnumerable<WhatsAppCampaignVariableMap> mappings,
            string? bodyText)
        {
            var errors = new List<string>();
            var required = PlaceholderRegex.Matches(bodyText ?? "")
                .Select(m => "{{" + m.Groups[1].Value + "}}")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var ph in required)
            {
                var map = mappings?.FirstOrDefault(m =>
                    string.Equals(NormalizePlaceholder(m.placeholder), NormalizePlaceholder(ph), StringComparison.OrdinalIgnoreCase));
                if (map == null)
                {
                    errors.Add($"Missing variable mapping for {ph}.");
                    continue;
                }

                if (string.Equals(map.source_type, "fixed", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(map.fixed_value) && !map.allow_empty)
                        errors.Add($"Fixed value required for {ph}.");
                }
                else
                {
                    if (!AllowedFieldKeys.Contains(map.source_key ?? ""))
                        errors.Add($"Unsupported variable source '{map.source_key}' for {ph}.");
                    if (string.IsNullOrWhiteSpace(map.fallback_value) && !map.allow_empty)
                        errors.Add($"Fallback text is required for {ph} so empty lead fields are never sent to Meta.");
                }
            }

            return errors;
        }

        public static string NormalizePlaceholder(string? ph)
        {
            ph = (ph ?? "").Trim();
            if (PlaceholderRegex.IsMatch(ph)) return ph;
            if (int.TryParse(ph, out var n)) return "{{" + n + "}}";
            return ph;
        }

        public static Dictionary<string, string> LeadFieldBag(
            string? name = null,
            string? ownerName = null,
            string? businessName = null,
            string? city = null,
            string? area = null,
            string? category = null,
            string? website = null,
            string? mobile = null)
        {
            var display = FirstNonEmpty(ownerName, name, businessName);
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["customer_name"] = display,
                ["lead_name"] = FirstNonEmpty(name, display),
                ["owner_name"] = ownerName ?? "",
                ["business_name"] = businessName ?? "",
                ["city"] = city ?? "",
                ["area"] = area ?? "",
                ["category"] = category ?? "",
                ["website"] = website ?? "",
                ["phone"] = WhatsAppInboundContactRules.NormalizePhoneDigits(mobile),
            };
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            }
            return "";
        }
    }
}
