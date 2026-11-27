using System.Text;
using System.Text.Json;
using appointza.AI.Abstractions;
using appointza.AI.Models;
using appointza.Models.Hospitality;
using appointza.Services;

namespace appointza.AI.Tools
{
    public sealed class ListAvailableRoomsTool : IAssistantTool
    {
        private readonly OrganisationRoomService _rooms;

        public ListAvailableRoomsTool(OrganisationRoomService rooms)
        {
            _rooms = rooms;
        }

        public string Name => "list_available_rooms";
        public bool RequiresConfirmation => false;

        public string Description =>
            "List rooms that are available on a specific date for the current organisation location.";

        public string ParametersJson => """
            {
              "type": "object",
              "properties": {
                "date": {
                  "type": "string",
                  "description": "Date in yyyy-MM-dd. Defaults to today."
                }
              }
            }
            """;

        public async Task<object> ExecuteAsync(
            JsonElement arguments,
            AssistantUserContext context,
            CancellationToken cancellationToken = default)
        {
            if (context.OrganisationId <= 0)
                return Fail("Organisation context is required.");

            var date = "today";
            if (arguments.ValueKind == JsonValueKind.Object &&
                arguments.TryGetProperty("date", out var d) &&
                d.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(d.GetString()))
            {
                date = d.GetString()!.Trim();
            }

            if (string.Equals(date, "today", StringComparison.OrdinalIgnoreCase))
                date = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
            else if (string.Equals(date, "tomorrow", StringComparison.OrdinalIgnoreCase))
                date = DateOnly.FromDateTime(DateTime.Now.AddDays(1)).ToString("yyyy-MM-dd");

            if (!DateOnly.TryParse(date, out var parsed))
                return Fail("Please provide a valid date like 2026-11-20.");

            var board = await _rooms.GetStatusBoard(new OrganisationRoomStatusReq
            {
                organisation_id = context.OrganisationId,
                organisation_location_id = context.OrganisationLocationId,
                date = parsed.ToString("yyyy-MM-dd")
            });

            var available = (board.rooms ?? [])
                .Where(r => string.Equals(r.availability_state, "Available", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.floor_number)
                .ThenBy(r => r.room_number)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"Available rooms on {parsed:yyyy-MM-dd}: {available.Count} of {board.rooms?.Count ?? 0}.");
            if (available.Count == 0)
            {
                sb.Append("No rooms are available on that date.");
            }
            else
            {
                foreach (var room in available.Take(20))
                {
                    var label = string.IsNullOrWhiteSpace(room.room_name)
                        ? room.room_number
                        : $"{room.room_number} ({room.room_name})";
                    sb.AppendLine($"• {label} — {room.room_type}, floor {room.floor_number}");
                }
                if (available.Count > 20)
                    sb.AppendLine($"…and {available.Count - 20} more.");
            }

            return new AssistantToolResult
            {
                success = true,
                actionId = Name,
                message = sb.ToString().Trim(),
                data = new
                {
                    date = parsed.ToString("yyyy-MM-dd"),
                    availableCount = available.Count,
                    rooms = available.Select(r => new
                    {
                        r.id,
                        r.room_number,
                        r.room_name,
                        r.room_type,
                        r.floor_number,
                        r.availability_state
                    }).ToList()
                }
            };
        }

        private static AssistantToolResult Fail(string message) => new()
        {
            success = false,
            message = message
        };
    }
}
