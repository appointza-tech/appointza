using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;
using appointza.Models;
using appointza.Services;

namespace appointza.AI.Tools
{
    public sealed class CreateServiceTool : IAssistantTool
    {
        private readonly OrganisationServicesService _services;

        public CreateServiceTool(OrganisationServicesService services)
        {
            _services = services;
        }

        public string Name => "create_service";
        public bool RequiresConfirmation => true;

        public string Description =>
            "Create a catalogue service. Requires name. Optional price and durationMinutes.";

        public string ParametersJson => """
            {
              "type": "object",
              "properties": {
                "name": { "type": "string" },
                "price": { "type": "number" },
                "durationMinutes": { "type": "integer" }
              },
              "required": ["name"]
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
                return Fail("Service name is required. Example: create service Haircut price 500");

            var price = ReadLong(arguments, "price");
            var duration = ReadLong(arguments, "durationMinutes", 30);
            if (duration <= 0) duration = 30;

            var item = new OrganisationServices
            {
                Servicename = name.Trim(),
                prize = price,
                weekday_price = price,
                weekend_price = price,
                timetaken = duration,
                show_price = true,
                is_price_different = false,
                Iscombo = false,
                offerprize = 0,
                code = "",
                notes = "",
                organisationid = context.OrganisationId,
                organisationlocationid = context.OrganisationLocationId,
                servicesids = new OrganisationServices.ServicesidsData(),
                attributes = new OrganisationServices.AttributesData(),
                isactive = true
            };

            var saved = await _services.Insert(item);
            return new AssistantToolResult
            {
                businessActivation = new appointza.AI.Models.BusinessActivationDto
                {
                    is_first_catalog_item = saved.is_first_catalog_item,
                    first_item_type = "service",
                    org_id = saved.organisationid,
                    location_id = saved.organisationlocationid,
                },
                success = true,
                actionId = Name,
                message = $"Service \"{saved.Servicename}\" created successfully (id {saved.id}).",
                data = new
                {
                    saved.id,
                    name = saved.Servicename,
                    price = saved.prize,
                    durationMinutes = saved.timetaken
                }
            };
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

        private static AssistantToolResult Fail(string message) => new()
        {
            success = false,
            message = message
        };
    }
}
