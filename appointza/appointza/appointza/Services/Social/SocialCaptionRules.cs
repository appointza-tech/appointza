using System.Globalization;
using System.Text.RegularExpressions;
using appointza.Models;

namespace appointza.Services
{
    public static class SocialCaptionRules
    {
        private static readonly Regex UrlRegex = new(
            @"https?://[^\s]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static int CountGraphemes(string? text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var enumerator = StringInfo.GetTextElementEnumerator(text);
            var count = 0;
            while (enumerator.MoveNext()) count++;
            return count;
        }

        public static int CountUrls(string? text) =>
            string.IsNullOrEmpty(text) ? 0 : UrlRegex.Matches(text).Count;

        public static SocialCaptionLimitDto LimitFor(string network)
        {
            network = (network ?? "").Trim().ToLowerInvariant();
            return network switch
            {
                SocialNetworks.FacebookPage => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 63206, max_images = 10, max_videos = 1,
                    notes = "Facebook Pages feed posts."
                },
                SocialNetworks.Instagram => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 2200, media_required = true, max_images = 10, max_videos = 1,
                    notes = "Instagram feed requires media. Caption max 2200 characters; 30 hashtags."
                },
                SocialNetworks.LinkedIn => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 3000, max_images = 9, max_videos = 1,
                    notes = "LinkedIn Posts API commentary limit is 3000 characters."
                },
                SocialNetworks.Threads => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 500, max_images = 10, max_videos = 1,
                    notes = "Threads posts are limited to 500 characters."
                },
                SocialNetworks.Bluesky => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 300, counts_urls_as_fixed = false, max_images = 4, max_videos = 1,
                    notes = "Bluesky counts graphemes; max 300. Links become rich-text facets."
                },
                SocialNetworks.X => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 280, counts_urls_as_fixed = true, url_weight = 23, max_images = 4, max_videos = 1,
                    notes = "X free posts are 280 weighted characters; URLs count as 23. API access is pay-per-use."
                },
                SocialNetworks.TikTok => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 2200, media_required = true, max_images = 0, max_videos = 1,
                    notes = "TikTok publishing is Phase 2."
                },
                SocialNetworks.YouTube => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 5000, media_required = true, max_videos = 1,
                    notes = "YouTube description limit; Phase 2."
                },
                SocialNetworks.Pinterest => new SocialCaptionLimitDto
                {
                    network = network, max_graphemes = 500, media_required = true, max_images = 1,
                    notes = "Pinterest pin description; Phase 2."
                },
                _ => new SocialCaptionLimitDto { network = network, max_graphemes = 2200 }
            };
        }

        public static int WeightedLength(string network, string? text)
        {
            var limit = LimitFor(network);
            var value = text ?? "";
            if (!limit.counts_urls_as_fixed)
                return CountGraphemes(value);

            var withoutUrls = UrlRegex.Replace(value, "");
            return CountGraphemes(withoutUrls) + CountUrls(value) * Math.Max(1, limit.url_weight);
        }

        public static List<SocialValidationIssue> Validate(
            string network,
            string? caption,
            IReadOnlyList<SocialMediaAssetDto>? media)
        {
            var issues = new List<SocialValidationIssue>();
            var limit = LimitFor(network);
            var length = WeightedLength(network, caption);
            if (length > limit.max_graphemes)
            {
                issues.Add(new SocialValidationIssue
                {
                    network = network,
                    code = "caption_too_long",
                    message = $"{network} caption is {length} / {limit.max_graphemes}."
                });
            }

            var items = media ?? Array.Empty<SocialMediaAssetDto>();
            var images = items.Count(m => m.kind is SocialMediaKinds.Image or SocialMediaKinds.Gif);
            var videos = items.Count(m => m.kind == SocialMediaKinds.Video);

            if (limit.media_required && items.Count == 0)
            {
                issues.Add(new SocialValidationIssue
                {
                    network = network,
                    code = "media_required",
                    message = $"{network} requires at least one media attachment."
                });
            }
            if (images > limit.max_images && limit.max_images >= 0)
            {
                issues.Add(new SocialValidationIssue
                {
                    network = network,
                    code = "too_many_images",
                    message = $"{network} allows at most {limit.max_images} images."
                });
            }
            if (videos > limit.max_videos)
            {
                issues.Add(new SocialValidationIssue
                {
                    network = network,
                    code = "too_many_videos",
                    message = $"{network} allows at most {limit.max_videos} video."
                });
            }
            if (network == SocialNetworks.Instagram)
            {
                var hashtags = Regex.Matches(caption ?? "", @"#\w+").Count;
                if (hashtags > 30)
                {
                    issues.Add(new SocialValidationIssue
                    {
                        network = network,
                        code = "too_many_hashtags",
                        message = "Instagram allows at most 30 hashtags."
                    });
                }
            }
            return issues;
        }
    }
}
