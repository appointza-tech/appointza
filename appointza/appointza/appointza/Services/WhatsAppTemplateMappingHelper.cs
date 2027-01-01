using System.Text.Json;
using System.Text.RegularExpressions;
using appointza.Models;

namespace appointza.Services
{
    /// <summary>
    /// Template-level CRM variable maps. Saved on the template and reused for inbox, campaigns, drips, and automations.
    /// </summary>
    public static class WhatsAppTemplateMappingHelper
    {
        private static readonly Regex PlaceholderRegex = new(@"\{\{(\d+)\}\}", RegexOptions.Compiled);

        public static readonly string[] DefaultFieldKeys =
        {
            "lead_name",
            "business_name",
            "city",
            "area",
            "phone",
            "owner_name",
            "category",
            "website",
        };

        public static List<int> CollectPlaceholders(string? text)
        {
            var found = new SortedSet<int>();
            foreach (Match m in PlaceholderRegex.Matches(text ?? ""))
            {
                if (int.TryParse(m.Groups[1].Value, out var n) && n > 0) found.Add(n);
            }
            return found.ToList();
        }

        public static string BodyText(string? componentsJson, string? fallbackContent)
        {
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(componentsJson) ? "[]" : componentsJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in doc.RootElement.EnumerateArray())
                    {
                        var type = c.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                        if (!string.Equals(type, "BODY", StringComparison.OrdinalIgnoreCase)) continue;
                        if (c.TryGetProperty("text", out var tx))
                        {
                            var body = tx.GetString() ?? "";
                            if (!string.IsNullOrWhiteSpace(body)) return body;
                        }
                    }
                }
            }
            catch { /* ignore */ }
            return fallbackContent ?? "";
        }

        public static string DefaultFieldKey(int index)
        {
            var i = Math.Max(index - 1, 0);
            if (i >= DefaultFieldKeys.Length) i = DefaultFieldKeys.Length - 1;
            return DefaultFieldKeys[i];
        }

        public static string FallbackFor(int index) => index == 1 ? "there" : "your property";

        public static List<WhatsAppTemplateVariableMapping> Parse(string? json)
        {
            try
            {
                return JsonSerializer.Deserialize<List<WhatsAppTemplateVariableMapping>>(
                    string.IsNullOrWhiteSpace(json) ? "[]" : json) ?? new List<WhatsAppTemplateVariableMapping>();
            }
            catch
            {
                return new List<WhatsAppTemplateVariableMapping>();
            }
        }

        public static string CorrectMappingKey(int index, string? mappingKey, string? bodyText)
        {
            var current = (mappingKey ?? "").Trim();
            var body = bodyText ?? "";
            if (index <= 0) return string.IsNullOrEmpty(current) ? DefaultFieldKey(1) : current;
            if (string.IsNullOrWhiteSpace(body))
                return string.IsNullOrEmpty(current) ? DefaultFieldKey(index) : current;

            var token = "{{" + index + "}}";
            var stayOutreach =
                body.Contains("homestay", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("Google Maps", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("Appointza page", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("direct-booking", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("room photos", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("Tamil Nadu stays", StringComparison.OrdinalIgnoreCase);

            if (!stayOutreach)
                return string.IsNullOrEmpty(current) ? DefaultFieldKey(index) : current;

            if (Regex.IsMatch(body, @"stays in\s*" + Regex.Escape(token), RegexOptions.IgnoreCase))
                return "city";

            if (index == 1)
                return string.IsNullOrEmpty(current) ? "lead_name" : current;

            if (string.IsNullOrEmpty(current) ||
                string.Equals(current, "organisation_name", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(current, "booking_datetime", StringComparison.OrdinalIgnoreCase))
            {
                return "business_name";
            }

            return current;
        }

        public static List<WhatsAppTemplateVariableMapping> Normalize(
            IEnumerable<WhatsAppTemplateVariableMapping>? mappings,
            IEnumerable<int> placeholders,
            string? bodyText = null)
        {
            var byIndex = new Dictionary<int, WhatsAppTemplateVariableMapping>();
            foreach (var m in mappings ?? Array.Empty<WhatsAppTemplateVariableMapping>())
            {
                var index = m.index > 0 ? m.index : ParseIndex(m.placeholder);
                if (index <= 0) continue;
                var key = (m.mapping_key ?? "").Trim();
                if (string.IsNullOrEmpty(key) || !WhatsAppCampaignVariableResolver.AllowedFieldKeys.Contains(key))
                    key = DefaultFieldKey(index);
                key = CorrectMappingKey(index, key, bodyText);
                byIndex[index] = new WhatsAppTemplateVariableMapping
                {
                    index = index,
                    placeholder = "{{" + index + "}}",
                    mapping_key = key,
                    label = string.IsNullOrWhiteSpace(m.label) ? key : m.label.Trim(),
                };
            }

            var result = new List<WhatsAppTemplateVariableMapping>();
            foreach (var n in placeholders.Distinct().OrderBy(x => x))
            {
                if (byIndex.TryGetValue(n, out var existing))
                {
                    existing.mapping_key = CorrectMappingKey(n, existing.mapping_key, bodyText);
                    result.Add(existing);
                    continue;
                }
                var key = CorrectMappingKey(n, DefaultFieldKey(n), bodyText);
                result.Add(new WhatsAppTemplateVariableMapping
                {
                    index = n,
                    placeholder = "{{" + n + "}}",
                    mapping_key = key,
                    label = key,
                });
            }
            return result;
        }

        public static List<string> Validate(
            IEnumerable<WhatsAppTemplateVariableMapping>? mappings,
            string? bodyText)
        {
            var errors = new List<string>();
            var required = CollectPlaceholders(bodyText);
            var normalized = Normalize(mappings, required, bodyText);
            foreach (var n in required)
            {
                var map = normalized.FirstOrDefault(m => m.index == n);
                if (map == null)
                {
                    errors.Add($"Map a CRM field for {{{{{n}}}}}.");
                    continue;
                }
                if (!WhatsAppCampaignVariableResolver.AllowedFieldKeys.Contains(map.mapping_key ?? ""))
                    errors.Add($"Unsupported field '{map.mapping_key}' for {{{{{n}}}}}.");
            }
            return errors;
        }

        public static List<WhatsAppCampaignVariableMap> ToCampaignMaps(
            string? mappingsJson,
            string? componentsJson,
            string? content)
        {
            var body = BodyText(componentsJson, content);
            var placeholders = CollectPlaceholders(body);
            return Normalize(Parse(mappingsJson), placeholders, body)
                .Select(m => new WhatsAppCampaignVariableMap
                {
                    placeholder = m.placeholder,
                    source_type = "field",
                    source_key = m.mapping_key,
                    fixed_value = "",
                    fallback_value = FallbackFor(m.index),
                    allow_empty = false,
                })
                .ToList();
        }

        public static List<WhatsAppCampaignVariableMap> PreferTemplateThenSaved(
            List<WhatsAppCampaignVariableMap>? saved,
            string? mappingsJson,
            string? componentsJson,
            string? content)
        {
            var body = BodyText(componentsJson, content);
            List<WhatsAppCampaignVariableMap> maps;
            if (Parse(mappingsJson).Count > 0)
                maps = ToCampaignMaps(mappingsJson, componentsJson, content);
            else if (saved != null && saved.Count > 0)
                maps = saved;
            else
                maps = ToCampaignMaps(mappingsJson, componentsJson, content);

            foreach (var map in maps)
            {
                var index = ParseIndex(map.placeholder);
                if (index <= 0) continue;
                map.source_key = CorrectMappingKey(index, map.source_key, body);
            }
            return maps;
        }

        public static string RenderBody(string? body, IReadOnlyList<string>? values)
        {
            var text = body ?? "";
            if (values == null || values.Count == 0) return text;
            return PlaceholderRegex.Replace(text, m =>
            {
                if (!int.TryParse(m.Groups[1].Value, out var n) || n <= 0) return m.Value;
                var idx = n - 1;
                if (idx >= values.Count) return m.Value;
                var value = (values[idx] ?? "").Trim();
                return string.IsNullOrEmpty(value) ? m.Value : value;
            });
        }

        public static List<string> ResolveBodyParameters(
            string? mappingsJson,
            string? componentsJson,
            string? content,
            IReadOnlyDictionary<string, string> fields,
            string customerName,
            string phone,
            string organisationName,
            IList<string>? overrides = null)
        {
            var body = BodyText(componentsJson, content);
            var maps = ToCampaignMaps(mappingsJson, componentsJson, content);
            var vars = WhatsAppCampaignVariableResolver.Resolve(maps, fields, customerName, phone, organisationName);
            var values = new List<string>();
            var placeholders = CollectPlaceholders(body);
            for (var i = 0; i < placeholders.Count; i++)
            {
                var n = placeholders[i];
                var key = "{{" + n + "}}";
                var auto = vars.TryGetValue(key, out var v) ? v : FallbackFor(n);
                var over = overrides != null && i < overrides.Count ? (overrides[i] ?? "").Trim() : "";
                values.Add(!string.IsNullOrWhiteSpace(over) ? over : (string.IsNullOrWhiteSpace(auto) ? FallbackFor(n) : auto));
            }
            return values;
        }

        private static int ParseIndex(string? placeholder)
        {
            var m = PlaceholderRegex.Match(placeholder ?? "");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : 0;
        }
    }
}
