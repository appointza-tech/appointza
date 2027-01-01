using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using appointza.Models.Hospitality;

namespace appointza.Utils
{
    public static class RoomPhotoTemplate
    {
        public static List<string> Collect(OrganisationRoom? room)
        {
            var result = new List<string>();
            if (room == null) return result;
            void Add(string? value)
            {
                var v = (value ?? "").Trim();
                if (v.Length > 0 && v != "0" && !result.Contains(v)) result.Add(v);
            }
            Add(room.main_photo);
            foreach (var photo in room.gallery_photos ?? []) Add(photo);
            return result;
        }

        public static string Name(OrganisationRoom? room) =>
            room == null ? "Room" :
            !string.IsNullOrWhiteSpace(room.room_name) ? room.room_name.Trim() : $"Room {room.room_number}".Trim();

        public static string Url(string? value, string? apiBaseUrl, int width = FileThumbnail.ListWidth)
        {
            var v = (value ?? "").Trim();
            if (v.Length == 0) return "";
            if (long.TryParse(v, out var id) && id > 0)
                return $"{(apiBaseUrl ?? "").TrimEnd('/')}/api/Files/Get?id={id}&w={width}";
            if (Regex.IsMatch(v, @"/api/Files/Get\?id=\d+$", RegexOptions.IgnoreCase))
                return $"{v}&w={width}";
            if (v.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || v.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || (v.StartsWith("/", StringComparison.Ordinal) && !v.StartsWith("//", StringComparison.Ordinal)))
                return v;
            return "";
        }

        public static string FirstUrl(OrganisationRoom? room, string? apiBaseUrl) =>
            Collect(room).Select(p => Url(p, apiBaseUrl)).FirstOrDefault(u => u.Length > 0) ?? "";

        static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

        const string FrameStyle = "position:relative;width:100%;aspect-ratio:4/3;overflow:hidden;background:#f1f5f9;border-radius:8px;";
        const string ImageStyle = "display:block;width:100%;height:100%;aspect-ratio:4/3;object-fit:cover;background:#f1f5f9;";

        static string Img(string url, string name) =>
            $"<img src=\"{E(url)}\" alt=\"{E(name)}\" loading=\"lazy\" decoding=\"async\" data-room-photo=\"1\" style=\"{ImageStyle}\" />";

        static string Placeholder(string name) =>
            $"<div role=\"img\" aria-label=\"{E(name)}\" style=\"{FrameStyle}display:flex;align-items:center;justify-content:center;color:#64748b;font-size:0.85rem;\">No photo</div>";

        public static string Render(OrganisationRoom? room, string? apiBaseUrl)
        {
            var name = Name(room);
            var urls = Collect(room).Select(p => Url(p, apiBaseUrl)).Where(u => u.Length > 0).ToList();
            if (urls.Count == 0)
                return $"<div data-room-photos=\"1\">{Placeholder(name)}</div>";
            if (urls.Count == 1)
                return $"<div data-room-photos=\"1\" style=\"{FrameStyle}\">{Img(urls[0], name)}</div>";

            var sb = new StringBuilder();
            sb.Append($"<div data-room-photos=\"1\" role=\"region\" aria-label=\"{E(name)}\" tabindex=\"0\" style=\"display:flex;width:100%;overflow-x:auto;scroll-snap-type:x mandatory;border-radius:8px;\">");
            foreach (var url in urls)
                sb.Append($"<div style=\"{FrameStyle}flex:0 0 100%;scroll-snap-align:start;\">{Img(url, name)}</div>");
            sb.Append("</div>");
            return sb.ToString();
        }

        /// <summary>
        /// Replaces a template's own room image with a consistent lazy 4:3 image, or adds one
        /// when the room card has none. Runs before other tokens are substituted.
        /// </summary>
        public static string PrepareLoop(string? loop, OrganisationRoom? room, string? apiBaseUrl, string? firstUrl)
        {
            loop ??= "";
            var rendered = false;
            var result = Regex.Replace(loop, @"<img\b[^>]*\{\{(?:room\.)?(?:image_url|image_html)\}\}[^>]*>|<img\b[^>]*\{\{room\.main_photo\}\}[^>]*>",
                match => {
                    if (rendered) return match.Value;
                    rendered = true;
                    return HtmlToken;
                },
                RegexOptions.IgnoreCase);

            if (!rendered && !loop.Contains(HtmlToken, StringComparison.OrdinalIgnoreCase)
                && !loop.Contains("{{room.main_photo}}", StringComparison.OrdinalIgnoreCase)
                && !loop.Contains("{{room.image_url}}", StringComparison.OrdinalIgnoreCase)
                && !loop.Contains("{{image_url}}", StringComparison.OrdinalIgnoreCase))
            {
                var container = Regex.Match(result, @"^\s*<(article|div|li|a)\b[^>]*>", RegexOptions.IgnoreCase);
                result = container.Success
                    ? result.Insert(container.Length, HtmlToken)
                    : HtmlToken + result;
            }

            return result
                .Replace(HtmlToken, Render(room, apiBaseUrl))
                .Replace("{{room.image_url}}", E(firstUrl))
                .Replace("{{image_url}}", E(firstUrl))
                .Replace("{{room.image_alt}}", E(Name(room)));
        }

        const string HtmlToken = "{{room.image_html}}";
    }
}
