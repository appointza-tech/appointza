using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;
using appointza.Models.Hospitality;
using appointza.Services;

namespace appointza.AI.Tools
{
    public sealed class CreateRoomTool : IAssistantTool
    {
        private readonly OrganisationRoomService _rooms;

        public CreateRoomTool(OrganisationRoomService rooms)
        {
            _rooms = rooms;
        }

        public string Name => "create_room";
        public bool RequiresConfirmation => true;

        public string Description =>
            "Create a hospitality room for the organisation. Requires roomNumber. Optional roomName, roomType, floorNumber, pricePerNight.";

        public string ParametersJson => """
            {
              "type": "object",
              "properties": {
                "roomNumber": { "type": "string" },
                "roomName": { "type": "string" },
                "roomType": { "type": "string", "description": "single, double, suite, etc." },
                "floorNumber": { "type": "integer" },
                "pricePerNight": { "type": "number" }
              },
              "required": ["roomNumber"]
            }
            """;

        public async Task<object> ExecuteAsync(
            JsonElement arguments,
            AssistantUserContext context,
            CancellationToken cancellationToken = default)
        {
            if (context.OrganisationId <= 0)
                return Fail("Organisation context is required.");
            if (context.OrganisationLocationId <= 0)
                return Fail("Select a location first, then create a room.");

            var roomNumber = ReadString(arguments, "roomNumber");
            if (string.IsNullOrWhiteSpace(roomNumber))
                return Fail("Room number is required. Example: create room 101");

            var room = new OrganisationRoom
            {
                organisation_id = context.OrganisationId,
                organisation_location_id = context.OrganisationLocationId,
                room_number = roomNumber.Trim(),
                room_name = ReadString(arguments, "roomName"),
                room_type = string.IsNullOrWhiteSpace(ReadString(arguments, "roomType"))
                    ? "double"
                    : ReadString(arguments, "roomType").Trim().ToLowerInvariant(),
                floor_number = (int)Math.Max(0, ReadLong(arguments, "floorNumber", 1)),
                status = "available",
                pricing = new RoomPricingData
                {
                    price_per_night = ReadDecimal(arguments, "pricePerNight")
                }
            };

            var saved = await _rooms.Save(room);
            return new AssistantToolResult
            {
                businessActivation = new appointza.AI.Models.BusinessActivationDto
                {
                    is_first_catalog_item = saved.is_first_catalog_item,
                    first_item_type = "room",
                    org_id = saved.organisation_id,
                    location_id = saved.organisation_location_id,
                },
                success = true,
                actionId = Name,
                message = $"Room {saved.room_number} created successfully (id {saved.id}).",
                data = new
                {
                    saved.id,
                    saved.room_number,
                    saved.room_name,
                    saved.room_type,
                    saved.floor_number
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
