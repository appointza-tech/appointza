using System.Text.Json;
using appointza.Models;

namespace appointza.Utils
{
    public class SiteTemplateDraftRequest
    {
        public string description { get; set; } = "";
        public List<string> chips { get; set; } = [];
        public long organisation_id { get; set; }
        public long organisation_location_id { get; set; }
        public string? organisation_name { get; set; }
        public string? theme { get; set; }
        /// <summary>Optional known capabilities so drafts include live blocks even without a DB round-trip.</summary>
        public bool has_rooms { get; set; }
        public bool has_services { get; set; }
        public bool has_events { get; set; }
    }

    public class SiteTemplateDraftResult
    {
        public string page_json { get; set; } = "";
        public List<string> live_blocks { get; set; } = [];
        public string message { get; set; } = "";
    }

    /// <summary>
    /// Deterministic, zero-billing website draft generator that prefers live Appointza data blocks
    /// (services, rooms, hours, booking CTAs) instead of hard-coded HTML.
    /// </summary>
    public static class SiteTemplateDraftGenerator
    {
        public static SiteTemplateDraftResult Generate(SiteTemplateDraftRequest req)
        {
            var description = (req.description ?? "").Trim();
            var chips = (req.chips ?? []).Select(c => c.Trim().ToLowerInvariant()).Where(c => c.Length > 0).Distinct().ToList();
            var seed = Math.Abs(HashCode.Combine(description, string.Join(',', chips), req.organisation_id));

            var blocks = new List<Dictionary<string, object?>>
            {
                Block("hero-1", "hero", seed, new Dictionary<string, object?>
                {
                    ["variant"] = chips.Contains("colours") ? 2 : 1,
                    ["title"] = "{{organisationdetail.name}}",
                    ["subtitle"] = string.IsNullOrWhiteSpace(req.theme) ? "{{organisationdetail.tagline}}" : req.theme,
                    ["buttonText"] = "Book appointment",
                    ["useLiveBookUrl"] = true,
                }),
                Block("about-1", "about", seed + 1, new Dictionary<string, object?>
                {
                    ["title"] = string.IsNullOrWhiteSpace(req.organisation_name)
                        ? "About us"
                        : $"About {req.organisation_name}",
                    ["content"] = string.IsNullOrWhiteSpace(description)
                        ? "{{#organisationnotes}}{{organisationdetail.notes}}{{/organisationnotes}}"
                        : description,
                }),
                Block("appointza-services-1", "appointza-services", seed + 2, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-rooms-1", "appointza-rooms", seed + 3, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-events-1", "appointza-events", seed + 4, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-hospitality-packages-1", "appointza-hospitality-packages", seed + 5, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-guest-services-1", "appointza-guest-services", seed + 6, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-food-menu-1", "appointza-food-menu", seed + 7, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-facilities-1", "appointza-facilities", seed + 8, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-timings-1", "appointza-timings", seed + 9, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-hospitality-policies-1", "appointza-hospitality-policies", seed + 10, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-nearby-places-1", "appointza-nearby-places", seed + 11, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-location-images-1", "appointza-location-images", seed + 12, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-location-videos-1", "appointza-location-videos", seed + 13, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("appointza-reviews-1", "appointza-reviews", seed + 14, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("form-1", "form", seed + 15, new Dictionary<string, object?> { ["variant"] = 1, ["title"] = "Contact us" }),
                Block("appointza-location-1", "appointza-location", seed + 16, new Dictionary<string, object?> { ["variant"] = 1 }),
                Block("footer-1", "footer", seed + 17, new Dictionary<string, object?> { ["variant"] = 1, ["tagline"] = "{{organisationdetail.tagline}}" }),
            };

            var themeColors = chips.Contains("colours")
                ? new Dictionary<string, string> { ["primary"] = "#059669", ["accent"] = "#0d9488" }
                : new Dictionary<string, string> { ["primary"] = "#2563eb", ["accent"] = "#4f46e5" };

            var liveBlocks = blocks
                .Select(b => Convert.ToString(b["type"]) ?? "")
                .Where(t => t.StartsWith("appointza-", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var page = new Dictionary<string, object?>
            {
                ["id"] = $"draft-{req.organisation_location_id}-{seed}",
                ["name"] = string.IsNullOrWhiteSpace(req.organisation_name)
                    ? "Generated site"
                    : $"{req.organisation_name} site",
                ["slug"] = "home",
                ["blocks"] = blocks,
                ["themeColors"] = themeColors,
                ["generatedBy"] = "SiteTemplateDraftGenerator",
                ["liveData"] = true,
            };

            return new SiteTemplateDraftResult
            {
                page_json = JsonSerializer.Serialize(page),
                live_blocks = liveBlocks,
                message = "Draft ready. Nothing is live until you click Use this design and Save.",
            };
        }

        static Dictionary<string, object?> Block(string id, string type, int seed, Dictionary<string, object?> data) =>
            new()
            {
                ["id"] = id,
                ["type"] = type,
                ["visible"] = true,
                ["seed"] = seed,
                ["data"] = data,
            };
    }
}
