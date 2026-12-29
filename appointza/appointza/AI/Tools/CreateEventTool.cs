using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;
using appointza.Models;
using appointza.Services;

namespace appointza.AI.Tools
{
    public sealed class CreateEventTool : IAssistantTool
    {
        private readonly EventService _events;

        public CreateEventTool(EventService events)
        {
            _events = events;
        }

        public string Name => "create_event";
        public bool RequiresConfirmation => true;

        public string Description =>
            "Create an organisation event. Requires name and date (yyyy-MM-dd). Optional startTime, endTime, entryAmount, slotLimit.";

        public string ParametersJson => """
            {
              "type": "object",
              "properties": {
                "name": { "type": "string" },
                "date": { "type": "string", "description": "yyyy-MM-dd" },
                "startTime": { "type": "string", "description": "HH:mm" },
                "endTime": { "type": "string", "description": "HH:mm" },
                "entryAmount": { "type": "number" },
                "slotLimit": { "type": "integer" },
                "description": { "type": "string" }
              },
              "required": ["name", "date"]
            }
            """;

        public async Task<object> ExecuteAsync(
            JsonElement arguments,
            AssistantUserContext context,
            CancellationToken cancellationToken = default)
        {
            if (context.OrganisationId <= 0)
                return Fail("Organisation context is required.");

            var name = ReadString(arguments, "name");
            if (string.IsNullOrWhiteSpace(name))
                return Fail("Event name is required. Example: create event Diwali Night on 2026-11-25");

            var dateRaw = ReadString(arguments, "date");
            if (string.Equals(dateRaw, "today", StringComparison.OrdinalIgnoreCase))
                dateRaw = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
            else if (string.Equals(dateRaw, "tomorrow", StringComparison.OrdinalIgnoreCase))
                dateRaw = DateOnly.FromDateTime(DateTime.Now.AddDays(1)).ToString("yyyy-MM-dd");

            if (!DateOnly.TryParse(dateRaw, out var date))
                return Fail("Event date is required (yyyy-MM-dd).");

            var start = NormalizeTime(ReadString(arguments, "startTime"), "10:00");
            var end = NormalizeTime(ReadString(arguments, "endTime"), "18:00");
            var slots = (int)Math.Max(0, ReadLong(arguments, "slotLimit", 50));
            var amount = ReadDecimal(arguments, "entryAmount");

            var item = new Event
            {
                organisation_id = (int)context.OrganisationId,
                organisation_location_id = (int)Math.Max(0, context.OrganisationLocationId),
                event_name = name.Trim(),
                event_type = "single",
                event_date = date.ToDateTime(TimeOnly.MinValue),
                start_time = start,
                end_time = end,
                payment_type = amount > 0 ? "clientpay" : "userpay",
                entry_amount = amount,
                slot_limit = slots,
                remainingslot = slots,
                description = ReadString(arguments, "description"),
                dress_code = "",
                location = "",
                notes = "",
                is_public = true,
                status = "active",
                timing_config = new Event.TimingConfigData
                {
                    StartTime = start,
                    EndTime = end
                },
                images = new Event.ImagesData()
            };

            var saved = await _events.Insert(item);
            return new AssistantToolResult
            {
                businessActivation = new appointza.AI.Models.BusinessActivationDto
                {
                    is_first_catalog_item = saved.is_first_catalog_item,
                    first_item_type = "event",
                    org_id = saved.organisation_id,
                    location_id = saved.organisation_location_id,
                },
                success = true,
                actionId = Name,
                message = $"Event \"{saved.event_name}\" created for {date:yyyy-MM-dd} (id {saved.id}).",
                data = new
                {
                    saved.id,
                    saved.event_name,
                    date = date.ToString("yyyy-MM-dd"),
                    saved.start_time,
                    saved.end_time,
                    saved.entry_amount,
                    saved.slot_limit
                }
            };
        }

        private static string NormalizeTime(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            value = value.Trim();
            if (TimeOnly.TryParse(value, out var t))
                return t.ToString("HH:mm");
            return fallback;
        }

        private static string ReadString(JsonElement root, string name)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var p))
                return "";
            return p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : p.ToString();
        }

        private static long ReadLong(JsonElement root, string name, long fallback = 0)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var p))
                return fallback;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out var n)) return n;
            if (p.ValueKind == JsonValueKind.String && long.TryParse(p.GetString(), out var s)) return s;
            return fallback;
        }

        private static decimal ReadDecimal(JsonElement root, string name)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var p))
                return 0;
            if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var n)) return n;
            if (p.ValueKind == JsonValueKind.String && decimal.TryParse(p.GetString(), out var s)) return s;
            return 0;
        }

        private static AssistantToolResult Fail(string message) => new()
        {
            success = false,
            message = message
        };
    }
}
