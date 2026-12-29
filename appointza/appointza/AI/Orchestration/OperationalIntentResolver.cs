using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace appointza.AI.Orchestration
{
    public sealed class ResolvedOperationalIntent
    {
        public string ToolName { get; set; } = "";
        public string ArgumentsJson { get; set; } = "{}";
        public string Clarification { get; set; } = "";
    }

    /// <summary>
    /// Lightweight offline parser so create/list actions work without an OpenAI key.
    /// </summary>
    public static class OperationalIntentResolver
    {
        public static ResolvedOperationalIntent? TryResolve(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            var text = message.Trim();
            var lower = text.ToLowerInvariant();

            // Avoid treating pure navigation as create/list.
            if (Regex.IsMatch(lower, @"^(open|go to|show me the|take me to)\b") &&
                !lower.Contains("available") &&
                !lower.Contains("create") &&
                !lower.Contains("add "))
            {
                return null;
            }

            // Never treat how-to, help, explanation, or explicit read-only questions as mutating actions.
            if (IsHelpOrExplainQuestion(lower))
            {
                return null;
            }

            if (IsAvailableRooms(lower))
            {
                var date = ExtractDate(text) ?? "today";
                return new ResolvedOperationalIntent
                {
                    ToolName = "list_available_rooms",
                    ArgumentsJson = JsonSerializer.Serialize(new { date })
                };
            }

            if (IsCreateRoom(lower))
            {
                var roomNumber = ExtractRoomNumber(text);
                if (string.IsNullOrWhiteSpace(roomNumber))
                {
                    return new ResolvedOperationalIntent
                    {
                        Clarification = "Tell me the room number to create. Example: create room 101"
                    };
                }

                var floor = ExtractInt(text, @"\bfloor\s+(\d+)\b", 1);
                var price = ExtractMoney(text);
                var roomType = ExtractRoomType(lower);
                var roomName = ExtractQuotedName(text);

                return new ResolvedOperationalIntent
                {
                    ToolName = "create_room",
                    ArgumentsJson = JsonSerializer.Serialize(new
                    {
                        roomNumber,
                        roomName = roomName ?? "",
                        roomType,
                        floorNumber = floor,
                        pricePerNight = price
                    })
                };
            }

            if (IsCreateService(lower))
            {
                var name = ExtractNamedEntity(text, lower, new[] { "service", "சேவை" });
                if (string.IsNullOrWhiteSpace(name))
                {
                    return new ResolvedOperationalIntent
                    {
                        Clarification = "Tell me the service name. Example: create service Haircut price 500 duration 30"
                    };
                }

                var price = ExtractMoney(text);
                var duration = ExtractInt(text, @"\b(?:duration|mins?|minutes)\s*[:=]?\s*(\d+)\b", 30);
                if (duration == 30)
                {
                    // Also accept trailing number after price: "Haircut 500 30"
                    var trailing = Regex.Matches(text, @"\b(\d+)\b");
                    if (trailing.Count >= 2 &&
                        long.TryParse(trailing[^1].Groups[1].Value, out var d) &&
                        d is > 0 and <= 600)
                    {
                        duration = (int)d;
                    }
                }

                return new ResolvedOperationalIntent
                {
                    ToolName = "create_service",
                    ArgumentsJson = JsonSerializer.Serialize(new
                    {
                        name,
                        price,
                        durationMinutes = duration
                    })
                };
            }

            if (IsCreateEvent(lower))
            {
                var name = ExtractNamedEntity(text, lower, new[] { "event", "நிகழ்வு" });
                var date = ExtractDate(text);
                if (string.IsNullOrWhiteSpace(name))
                {
                    return new ResolvedOperationalIntent
                    {
                        Clarification = "Tell me the event name and date. Example: create event Diwali Night on 2026-11-25"
                    };
                }
                if (string.IsNullOrWhiteSpace(date))
                {
                    return new ResolvedOperationalIntent
                    {
                        Clarification = $"I need a date for \"{name}\". Example: create event {name} on 2026-11-25"
                    };
                }

                var amount = ExtractMoney(text);
                var slots = ExtractInt(text, @"\b(?:slots?|limit)\s*[:=]?\s*(\d+)\b", 50);
                var start = ExtractTime(text, @"\b(?:from|start)\s+(\d{1,2}:\d{2})\b") ?? "10:00";
                var end = ExtractTime(text, @"\b(?:to|until|end)\s+(\d{1,2}:\d{2})\b") ?? "18:00";

                return new ResolvedOperationalIntent
                {
                    ToolName = "create_event",
                    ArgumentsJson = JsonSerializer.Serialize(new
                    {
                        name,
                        date,
                        startTime = start,
                        endTime = end,
                        entryAmount = amount,
                        slotLimit = slots
                    })
                };
            }

            return null;
        }

        private static bool IsHelpOrExplainQuestion(string lower) =>
            Regex.IsMatch(lower, @"\b(how\s+do\s+i|how\s+to|how\s+can\s+i|where\s+do\s+i|where\s+can\s+i|what\s+is|can\s+you\s+explain|just\s+explain|explain\s+how|steps\s+to|guide\s+me|do\s+not\s+change|don't\s+change|do\s+not\s+create|don't\s+create|without\s+creating)\b") ||
            (lower.StartsWith("how ") || lower.StartsWith("why ") || lower.StartsWith("where ") || lower.StartsWith("what "));

        private static bool IsAvailableRooms(string lower) =>
            (lower.Contains("available") && lower.Contains("room")) ||
            lower.Contains("rooms available") ||
            lower.Contains("show available rooms") ||
            lower.Contains("list available rooms") ||
            (lower.Contains("vacant") && lower.Contains("room"));

        private static bool IsCreateRoom(string lower) =>
            Regex.IsMatch(lower, @"\b(create|add|new)\b.*\broom\b") ||
            Regex.IsMatch(lower, @"\broom\b.*\b(create|add)\b");

        private static bool IsCreateService(string lower) =>
            Regex.IsMatch(lower, @"\b(create|add|new)\b.*\bservice\b") ||
            Regex.IsMatch(lower, @"\bservice\b.*\b(create|add)\b");

        private static bool IsCreateEvent(string lower) =>
            Regex.IsMatch(lower, @"\b(create|add|new)\b.*\bevent\b") ||
            Regex.IsMatch(lower, @"\bevent\b.*\b(create|add)\b");

        private static string? ExtractRoomNumber(string text)
        {
            var m = Regex.Match(text, @"\broom\s+(?:number\s+)?([A-Za-z]?\d+[A-Za-z]?)\b", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(text, @"\b(?:no\.?|number)\s*([A-Za-z]?\d+[A-Za-z]?)\b", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string ExtractRoomType(string lower)
        {
            foreach (var t in new[] { "suite", "deluxe", "single", "double", "twin", "family" })
            {
                if (lower.Contains(t)) return t;
            }
            return "double";
        }

        private static string? ExtractQuotedName(string text)
        {
            var m = Regex.Match(text, "[\"']([^\"']+)[\"']");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string? ExtractNamedEntity(string text, string lower, string[] keywords)
        {
            var quoted = ExtractQuotedName(text);
            if (!string.IsNullOrWhiteSpace(quoted)) return quoted;

            foreach (var kw in keywords)
            {
                var idx = lower.IndexOf(kw, StringComparison.Ordinal);
                if (idx < 0) continue;
                var after = text[(idx + kw.Length)..].Trim();
                after = Regex.Replace(after, @"^(?:named|called|:|-)\s*", "", RegexOptions.IgnoreCase);
                after = Regex.Replace(after, @"\b(on|for|at|from|to|price|₹|rs\.?|inr|duration|mins?|minutes|slots?|limit|tomorrow|today)\b.*$", "", RegexOptions.IgnoreCase);
                after = after.Trim().Trim('-', ':', ',', '?', '.', '!');
                if (!string.IsNullOrWhiteSpace(after) &&
                    !after.Contains('?') &&
                    !Regex.IsMatch(after, @"\b(explain|do\s+not|don't|how\s+do\s+i|help\s+me)\b", RegexOptions.IgnoreCase) &&
                    !Regex.IsMatch(after, @"^\d+$"))
                    return after;
            }
            return null;
        }

        private static string? ExtractDate(string text)
        {
            var lower = text.ToLowerInvariant();
            if (lower.Contains("tomorrow")) return "tomorrow";
            if (Regex.IsMatch(lower, @"\btoday\b")) return "today";

            var iso = Regex.Match(text, @"\b(20\d{2}-\d{2}-\d{2})\b");
            if (iso.Success) return iso.Groups[1].Value;

            var dmy = Regex.Match(text, @"\b(\d{1,2}[/-]\d{1,2}[/-]20\d{2})\b");
            if (dmy.Success && DateTime.TryParse(dmy.Groups[1].Value, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out var dt))
                return DateOnly.FromDateTime(dt).ToString("yyyy-MM-dd");

            var named = Regex.Match(text, @"\b(\d{1,2}\s+(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\s+20\d{2})\b", RegexOptions.IgnoreCase);
            if (named.Success && DateTime.TryParse(named.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var ndt))
                return DateOnly.FromDateTime(ndt).ToString("yyyy-MM-dd");

            return null;
        }

        private static string? ExtractTime(string text, string pattern)
        {
            var m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        private static int ExtractInt(string text, string pattern, int fallback)
        {
            var m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var n)) return n;
            return fallback;
        }

        private static long ExtractMoney(string text)
        {
            var m = Regex.Match(text, @"\b(?:price|₹|rs\.?|inr)\s*[:=]?\s*(\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase);
            if (m.Success && long.TryParse(m.Groups[1].Value.Split('.')[0], out var n)) return n;

            // "Haircut 500" style — first sizable number after the verb phrase
            var nums = Regex.Matches(text, @"\b(\d{2,7})\b");
            if (nums.Count > 0 && long.TryParse(nums[0].Groups[1].Value, out var first))
            {
                // Avoid treating year-like values as price when a date exists nearby.
                if (first is >= 1900 and <= 2100) return 0;
                return first;
            }
            return 0;
        }
    }
}
