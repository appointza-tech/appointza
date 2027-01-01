using System.Globalization;
using System.Text.RegularExpressions;

namespace appointza.Utils
{
    /// <summary>Public-site display helpers shared by the server renderer.</summary>
    public static class PublicSiteDisplay
    {
        public static string PreferDisplayName(string? organisationName, string? locationName)
        {
            var organisation = (organisationName ?? "").Trim();
            var location = (locationName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(location))
                return organisation;
            if (LooksLikeLegalCompanyName(organisation) && !LooksLikeLegalCompanyName(location))
                return location;
            return string.IsNullOrWhiteSpace(organisation) ? location : organisation;
        }

        public static bool LooksLikeLegalCompanyName(string? name)
        {
            var text = (name ?? "").Trim();
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(
                text,
                @"\b(private\s+limited|pvt\.?\s*ltd\.?|opc|llp|limited|ltd\.?)\b",
                RegexOptions.IgnoreCase);
        }

        public static (string address1, string address2) DeduplicateAddress(string? address1, string? address2)
        {
            var a1 = (address1 ?? "").Trim();
            var a2 = (address2 ?? "").Trim();
            if (string.IsNullOrEmpty(a1) || string.IsNullOrEmpty(a2))
                return (a1, a2);
            if (a1.Contains(a2, StringComparison.OrdinalIgnoreCase))
                return (a1, "");
            if (a2.Contains(a1, StringComparison.OrdinalIgnoreCase))
                return (a2, "");
            return (a1, a2);
        }

        public static string FormatDistance(string? distanceText, decimal? distanceKm = null)
        {
            var text = (distanceText ?? "").Trim();
            if (string.IsNullOrEmpty(text) && distanceKm.HasValue)
                text = distanceKm.Value.ToString("0.##", CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(text))
                return "";
            if (Regex.IsMatch(text, @"[a-zA-Z\u00B7]"))
                return text;
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                return text + " km";
            return text;
        }

        public static string FormatTravelTime(string? travelTime)
        {
            var text = (travelTime ?? "").Trim();
            if (string.IsNullOrEmpty(text))
                return "";
            if (Regex.IsMatch(text, @"[a-zA-Z]"))
                return text;
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                return text + " min";
            return text;
        }

        public static string FormatInrPrice(string? rawPrice)
        {
            var trimmed = (rawPrice ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
                return "";
            if (trimmed.Contains('₹') || trimmed.StartsWith("Rs", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("INR", StringComparison.OrdinalIgnoreCase))
                return trimmed;
            var stripped = Regex.Replace(trimmed, @"^(?:₹|Rs\.?|INR)\s*", "", RegexOptions.IgnoreCase).Trim();
            var numericPart = stripped.Replace(",", "");
            var suffix = "";
            var slash = numericPart.IndexOf('/');
            if (slash >= 0)
            {
                suffix = numericPart[slash..];
                numericPart = numericPart[..slash].Trim();
            }
            if (decimal.TryParse(numericPart, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount > 0)
            {
                var formatted = amount.ToString("#,##0.##", CultureInfo.GetCultureInfo("en-IN"));
                return "₹" + formatted + suffix;
            }
            return trimmed;
        }

        public static string PublicCategory(string? category)
        {
            var text = (category ?? "").Trim();
            if (string.IsNullOrEmpty(text) || text.Equals("other", StringComparison.OrdinalIgnoreCase))
                return "";
            return text.Replace('_', ' ');
        }

        public static string ApplyPublicHtmlFixes(
            string html,
            string stayBookUrl,
            bool hasRooms,
            string cancellationPolicy,
            string paymentPolicy,
            string phone,
            string email,
            string address1,
            string address2)
        {
            var output = html ?? "";
            if (hasRooms && !string.IsNullOrWhiteSpace(stayBookUrl))
            {
                output = Regex.Replace(
                    output,
                    @"<a\b([^>]*?)href\s*=\s*([""'])[^""']*\2([^>]*)>([^<]*Book a stay[^<]*)</a>",
                    m => $"<a{m.Groups[1].Value}href={m.Groups[2].Value}{stayBookUrl}{m.Groups[2].Value}{m.Groups[3].Value}>{m.Groups[4].Value}</a>",
                    RegexOptions.IgnoreCase);
            }

            if (Regex.IsMatch(output, @"href\s*=\s*[""']#events[""']", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(output, @"\bid\s*=\s*[""']events[""']", RegexOptions.IgnoreCase))
            {
                var target = FirstExistingSectionId(output, "services", "rooms", "packages", "nearby", "guest-services", "contact");
                if (!string.IsNullOrEmpty(target))
                {
                    output = Regex.Replace(
                        output,
                        $@"(<([a-z0-9]+)\b[^>]*\bid\s*=\s*[""']{Regex.Escape(target)}[""'])",
                        "$1 id=\"events\"",
                        RegexOptions.IgnoreCase);
                }
            }

            output = Regex.Replace(
                output,
                @"<a\b[^>]*\bhref\s*=\s*[""']\s*[""'][^>]*>[\s\S]*?</a>",
                "",
                RegexOptions.IgnoreCase);

            if (string.IsNullOrWhiteSpace(cancellationPolicy))
                output = StripEmptyPolicyHeading(output, "Cancellation");
            if (string.IsNullOrWhiteSpace(paymentPolicy))
                output = StripEmptyPolicyHeading(output, "Payment");

            if (string.IsNullOrWhiteSpace(phone))
                output = StripBlankContactLabel(output, "Phone");
            if (string.IsNullOrWhiteSpace(email))
                output = StripBlankContactLabel(output, "Email");

            output = CollapseRepeatedAddress(output, address1, address2);
            return output;
        }

        public static string RewriteDeadBookAnchors(string html, string bookUrl)
        {
            var output = html ?? "";
            if (string.IsNullOrWhiteSpace(bookUrl))
                return output;

            foreach (var hash in new[] { "booking", "book" })
            {
                if (Regex.IsMatch(output, $@"\bid\s*=\s*[""']{hash}[""']", RegexOptions.IgnoreCase))
                    continue;
                output = Regex.Replace(
                    output,
                    $@"href\s*=\s*([""'])#{hash}\1",
                    m => $"href={m.Groups[1].Value}{bookUrl}{m.Groups[1].Value}",
                    RegexOptions.IgnoreCase);
            }

            output = Regex.Replace(
                output,
                @"<a\b([^>]*?)href\s*=\s*([""'])(?:#|javascript:void\(0\);?)?\2([^>]*)>(\s*Book(?:\s+now)?\s*)</a>",
                m => $"<a{m.Groups[1].Value}href={m.Groups[2].Value}{bookUrl}{m.Groups[2].Value}{m.Groups[3].Value}>{m.Groups[4].Value}</a>",
                RegexOptions.IgnoreCase);
            return output;
        }

        public static string InjectOfferingNavLinks(string html, bool hasRooms, bool hasEvents)
        {
            var output = html ?? "";
            if (hasRooms
                && Regex.IsMatch(output, @"\bid\s*=\s*[""']rooms[""']", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(output, @"href\s*=\s*[""']#rooms[""']", RegexOptions.IgnoreCase))
            {
                output = InjectNavLink(output, "#rooms", "Rooms");
            }
            if (hasEvents
                && Regex.IsMatch(output, @"\bid\s*=\s*[""']events[""']", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(output, @"href\s*=\s*[""']#events[""']", RegexOptions.IgnoreCase))
            {
                output = InjectNavLink(output, "#events", "Events");
            }
            return output;
        }

        static string InjectNavLink(string html, string href, string label)
        {
            var link = $"<a href=\"{href}\" class=\"az-nav-link\">{label}</a>";
            var navClose = Regex.Match(html, @"</nav>", RegexOptions.IgnoreCase);
            if (navClose.Success)
                return html.Insert(navClose.Index, link);
            var headerClose = Regex.Match(html, @"</header>", RegexOptions.IgnoreCase);
            if (headerClose.Success)
                return html.Insert(headerClose.Index, $"<nav>{link}</nav>");
            return html;
        }

        static string FirstExistingSectionId(string html, params string[] ids)
        {
            foreach (var id in ids)
            {
                if (Regex.IsMatch(html, $@"\bid\s*=\s*[""']{Regex.Escape(id)}[""']", RegexOptions.IgnoreCase))
                    return id;
            }
            return "";
        }

        static string StripEmptyPolicyHeading(string html, string heading)
        {
            return Regex.Replace(
                html,
                $@"<(h[1-6]|p|div|strong|span)\b[^>]*>\s*{Regex.Escape(heading)}\s*:?\s*</\1>\s*(?:<(p|div)\b[^>]*>\s*</\2>)?",
                "",
                RegexOptions.IgnoreCase);
        }

        static string StripBlankContactLabel(string html, string label)
        {
            html = Regex.Replace(
                html,
                $@"<(p|div|span|li|dt|dd)\b[^>]*>\s*{Regex.Escape(label)}\s*:?\s*</\1>",
                "",
                RegexOptions.IgnoreCase);
            html = Regex.Replace(
                html,
                $@"<(strong|b|span)\b[^>]*>\s*{Regex.Escape(label)}\s*:?\s*</\1>\s*",
                "",
                RegexOptions.IgnoreCase);
            return html;
        }

        static string CollapseRepeatedAddress(string html, string address1, string address2)
        {
            foreach (var fragment in new[] { address1, address2 })
            {
                var text = (fragment ?? "").Trim();
                if (text.Length < 8) continue;
                var encoded = System.Net.WebUtility.HtmlEncode(text);
                foreach (var value in new[] { text, encoded }.Distinct(StringComparer.Ordinal))
                {
                    var escaped = Regex.Escape(value);
                    html = Regex.Replace(
                        html,
                        $@"({escaped})(\s*(?:,|<br\s*/?>|</?p[^>]*>|</?div[^>]*>|\s)+){escaped}",
                        "$1",
                        RegexOptions.IgnoreCase);
                }
            }
            return html;
        }
    }
}
