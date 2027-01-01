using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using System.Text.RegularExpressions;
using System.Linq;
using Microsoft.AspNetCore.Mvc;

namespace appointza.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OrganisationSiteController : ControllerBase
    {
        ILogger<OrganisationSiteController> logger;
        OrganisationSiteService organisationsiteService;
        OrganisationService organisationService;
        OrganisationLocationService organisationLocationService;
        ReferenceValueService referenceValueService;
        EventService eventService;
        ReviewService? reviewService;

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime ExpiresUtc, OrganisationTemplateResolveRes Item)>
            PublicHtmlRenderCache = new(StringComparer.OrdinalIgnoreCase);
        
        public OrganisationSiteController(
            ILogger<OrganisationSiteController> logger,
            OrganisationSiteService organisationsiteService,
            OrganisationService organisationService,
            OrganisationLocationService organisationLocationService,
            ReferenceValueService referenceValueService,
            EventService eventService,
            ReviewService? reviewService = null)
        {
            this.logger = logger;
            this.organisationsiteService = organisationsiteService;
            this.organisationService = organisationService;
            this.organisationLocationService = organisationLocationService;
            this.referenceValueService = referenceValueService;
            this.eventService = eventService;
            this.reviewService = reviewService;
        }

        [HttpGet("Entity")]
        public async Task<ActionResult<ActionRes<OrganisationSite>>> Entity()
        {
            ActionRes<OrganisationSite> result = new ActionRes<OrganisationSite>()
            {
               item = new OrganisationSite()
            };

            return Ok(result);
        }

        [HttpPost("Select")]
        public async Task<ActionResult<ActionRes<List<OrganisationSite>>>> Select(ActionReq<OrganisationSiteSelectReq> req)
        {
            ActionRes<List<OrganisationSite>> result = new ActionRes<List<OrganisationSite>>();

            result.item = await organisationsiteService.Select(req.item);

            return Ok(result);
        }

        [HttpPost("Insert")]
        public async Task<ActionResult<ActionRes<OrganisationSite>>> Insert(ActionReq<OrganisationSite> req)
        {
            ActionRes<OrganisationSite> result = new ActionRes<OrganisationSite>();

            result.item = await organisationsiteService.Insert(req.item);

            return Ok(result);
        }

        [HttpPost("Update")]
        public async Task<ActionResult<ActionRes<OrganisationSite>>> Update(ActionReq<OrganisationSite> req)
        {
            ActionRes<OrganisationSite> result = new ActionRes<OrganisationSite>();

            result.item = await organisationsiteService.Update(req.item);

            return Ok(result);
        }

        [HttpPost("Save")]
        public async Task<ActionResult<ActionRes<OrganisationSite>>> Save(ActionReq<OrganisationSite> req)
        {
            ActionRes<OrganisationSite> result = new ActionRes<OrganisationSite>();

            if(req.item.id > 0){
                result.item = await organisationsiteService.Update(req.item);
            }else{
                result.item = await organisationsiteService.Insert(req.item);
            }

            return Ok(result);
        }

        [HttpPost("Delete")]
        public async Task<ActionResult<ActionRes<bool>>> Delete(ActionReq<OrganisationSiteDeleteReq> req)
        {
            ActionRes<bool> result = new ActionRes<bool>();

            result.item = await organisationsiteService.Delete(req.item);

            return Ok(result);
        }

        [HttpPost("GetSiteDetails")]
        public async Task<ActionResult<ActionRes<List<Sitedetails>>>> GetSiteDetails(ActionReq<long> req)
        {
            ActionRes<List<Sitedetails>> result = new ActionRes<List<Sitedetails>>();

            result.item = await organisationsiteService.GetSiteDetails(req.item);

            return Ok(result);
        }

        /// <summary>
        /// Deterministic live-block website draft (no paid LLM). Nothing is published until the client saves.
        /// </summary>
        [HttpPost("GenerateTemplateDraft")]
        public async Task<ActionResult<ActionRes<SiteTemplateDraftResult>>> GenerateTemplateDraft(
            ActionReq<SiteTemplateDraftRequest> req)
        {
            var item = req?.item ?? new SiteTemplateDraftRequest();
            if (item.organisation_location_id > 0)
            {
                try
                {
                    var sites = await organisationsiteService.GetSiteDetails(item.organisation_location_id);
                    var site = sites?.FirstOrDefault();
                    if (site != null)
                    {
                        item.has_services = item.has_services || (site.orgnaisatinservice?.Count ?? 0) > 0;
                        item.has_rooms = item.has_rooms || (site.hospitality_rooms?.Count ?? 0) > 0;
                        if (string.IsNullOrWhiteSpace(item.organisation_name))
                            item.organisation_name = site.organisationdetail?.name ?? "";
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "GenerateTemplateDraft could not load site details for location {LocationId}", item.organisation_location_id);
                }
            }

            var draft = SiteTemplateDraftGenerator.Generate(item);
            return Ok(new ActionRes<SiteTemplateDraftResult> { item = draft });
        }

        [HttpGet("GetSiteDetailsByOrgLocTempId/{orgloctempid}")]
        public async Task<ActionResult<ActionRes<List<Sitedetails>>>> GetSiteDetailsByOrgLocTempId(string orgloctempid)
        {
            try
            {
                var locationId = await organisationLocationService.GetLocationIdByOrgLocTempId(orgloctempid);
                if (locationId <= 0)
                {
                    return NotFound("Location not found");
                }

                var result = new ActionRes<List<Sitedetails>>
                {
                    item = await organisationsiteService.GetSiteDetails(locationId)
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error getting site details by orgloctempid: {OrgLocTempId}", orgloctempid);
                return StatusCode(500, "Internal server error");
            }
        }

        /// <summary>
        /// Single public endpoint: resolve GUID → load site + events → bind template → return HTML.
        /// UI should only render the returned html (no second GetSiteDetails / client render).
        /// </summary>
        [HttpGet("GetPublicHtml/{orgloctempid}")]
        public async Task<ActionResult<ActionRes<OrganisationTemplateResolveRes>>> GetPublicHtml(string orgloctempid)
        {
            try
            {
                var token = (orgloctempid ?? "").Trim();
                if (string.IsNullOrEmpty(token))
                {
                    return BadRequest(new ActionRes<OrganisationTemplateResolveRes>
                    {
                        error = "orgloctempid is required.",
                    });
                }

                var apiBaseUrl = PublicRequestOrigin.From(Request);
                var frontendBaseUrl = Request.Headers["Origin"].FirstOrDefault()
                    ?? Request.Headers["Referer"].FirstOrDefault()
                    ?? apiBaseUrl;
                if (Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var originUri))
                {
                    frontendBaseUrl = $"{originUri.Scheme}://{originUri.Authority}";
                }

                var cacheKey = $"guid:{token}|{apiBaseUrl}|{frontendBaseUrl}";
                if (PublicHtmlRenderCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresUtc > DateTime.UtcNow)
                {
                    ApplyPublicHtmlCacheHeaders(cached.Item.versionKey);
                    if (IsPublicHtmlNotModified(cached.Item.versionKey))
                        return StatusCode(304);
                    return Ok(new ActionRes<OrganisationTemplateResolveRes> { item = cached.Item });
                }

                var locationId = await organisationLocationService.GetLocationIdByOrgLocTempId(token);
                if (locationId <= 0)
                {
                    return NotFound(new ActionRes<OrganisationTemplateResolveRes>
                    {
                        error = "Location not found",
                    });
                }

                var loaded = await LoadPublicHtmlContextAsync(locationId, token);
                if (loaded.EarlyResponse != null)
                {
                    ApplyPublicHtmlCacheHeaders(loaded.EarlyResponse.versionKey);
                    if (IsPublicHtmlNotModified(loaded.EarlyResponse.versionKey))
                    {
                        return StatusCode(304);
                    }

                    return Ok(new ActionRes<OrganisationTemplateResolveRes> { item = loaded.EarlyResponse });
                }

                ApplyPublicHtmlCacheHeaders(loaded.VersionKey);
                if (IsPublicHtmlNotModified(loaded.VersionKey))
                {
                    return StatusCode(304);
                }

                var built = RenderPublicHtmlFromContext(loaded, apiBaseUrl, frontendBaseUrl);
                if (PublicHtmlRenderCache.Count > 200)
                    PublicHtmlRenderCache.Clear();
                PublicHtmlRenderCache[cacheKey] = (DateTime.UtcNow.AddSeconds(10), built);
                return Ok(new ActionRes<OrganisationTemplateResolveRes> { item = built });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "GetPublicHtml failed for {OrgLocTempId}", orgloctempid);
                return StatusCode(500, new ActionRes<OrganisationTemplateResolveRes>
                {
                    error = "Internal server error",
                });
            }
        }

        /// <summary>Same as GetPublicHtml but by numeric location id (subdomain fallback).</summary>
        [HttpGet("GetPublicHtmlByLocation/{locationId:long}")]
        public async Task<ActionResult<ActionRes<OrganisationTemplateResolveRes>>> GetPublicHtmlByLocation(long locationId)
        {
            try
            {
                if (locationId <= 0)
                {
                    return BadRequest(new ActionRes<OrganisationTemplateResolveRes>
                    {
                        error = "locationId is required.",
                    });
                }

                var apiBaseUrl = PublicRequestOrigin.From(Request);
                var frontendBaseUrl = Request.Headers["Origin"].FirstOrDefault()
                    ?? Request.Headers["Referer"].FirstOrDefault()
                    ?? apiBaseUrl;
                if (Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var originUri))
                {
                    frontendBaseUrl = $"{originUri.Scheme}://{originUri.Authority}";
                }

                var loaded = await LoadPublicHtmlContextAsync(locationId, "");
                if (loaded.EarlyResponse != null)
                {
                    ApplyPublicHtmlCacheHeaders(loaded.EarlyResponse.versionKey);
                    if (IsPublicHtmlNotModified(loaded.EarlyResponse.versionKey))
                    {
                        return StatusCode(304);
                    }

                    return Ok(new ActionRes<OrganisationTemplateResolveRes> { item = loaded.EarlyResponse });
                }

                ApplyPublicHtmlCacheHeaders(loaded.VersionKey);
                if (IsPublicHtmlNotModified(loaded.VersionKey))
                {
                    return StatusCode(304);
                }

                var built = RenderPublicHtmlFromContext(loaded, apiBaseUrl, frontendBaseUrl);
                return Ok(new ActionRes<OrganisationTemplateResolveRes> { item = built });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "GetPublicHtmlByLocation failed for {LocationId}", locationId);
                return StatusCode(500, new ActionRes<OrganisationTemplateResolveRes>
                {
                    error = "Internal server error",
                });
            }
        }

        private sealed class PublicHtmlLoadContext
        {
            public OrganisationTemplateResolveRes? EarlyResponse { get; init; }
            public Sitedetails? SiteDetail { get; init; }
            public IList<Event> Events { get; init; } = new List<Event>();
            public IList<string> Facilities { get; init; } = new List<string>();
            public OrganisationDetail? OrganisationDetail { get; init; }
            public string TemplateHtml { get; init; } = "";
            public string VersionKey { get; init; } = "";
            public string OrgLocTempIdHint { get; init; } = "";
            public long OrgId { get; init; }
            public long LocId { get; init; }
            public long TemplateId { get; init; }
        }

        private async Task<PublicHtmlLoadContext> LoadPublicHtmlContextAsync(long locationId, string orgLocTempIdHint)
        {
            var siteDetails = await organisationsiteService.GetSiteDetails(locationId);
            if (siteDetails == null || siteDetails.Count == 0)
            {
                return new PublicHtmlLoadContext
                {
                    EarlyResponse = new OrganisationTemplateResolveRes
                    {
                        organisationlocationid = locationId,
                        orgloctempid = orgLocTempIdHint ?? "",
                        html = BuildErrorHtml("Site Details Not Found", "No site details were returned for this location."),
                        versionKey = $"missing:{locationId}",
                    },
                };
            }

            var siteDetail = siteDetails[0];
            var orgId = siteDetail.organisationdetail?.id ?? 0;
            var locId = siteDetail.locationdetail?.id > 0 ? siteDetail.locationdetail.id : locationId;

            if (siteDetail.orgnaisatinservice != null && locId > 0)
            {
                siteDetail.orgnaisatinservice = siteDetail.orgnaisatinservice
                    .Where(s => s.organisationlocationid == 0 || s.organisationlocationid == locId)
                    .ToList();
            }

            var templateHtml = siteDetail.template_html ?? "";
            if (string.IsNullOrWhiteSpace(templateHtml) && siteDetail.locationdetail?.templateid > 0)
            {
                var templateId = siteDetail.locationdetail.templateid;
                var templateItems = await referenceValueService.Select(new ReferenceValueSelectReq
                {
                    id = templateId,
                    referencetypeid = 0,
                    organisationid = 0,
                    parentid = 0,
                });
                if (templateItems != null && templateItems.Count > 0)
                {
                    templateHtml = templateItems[0].description ?? "";
                }
            }

            if (string.IsNullOrWhiteSpace(templateHtml))
            {
                return new PublicHtmlLoadContext
                {
                    EarlyResponse = new OrganisationTemplateResolveRes
                    {
                        organisationid = orgId,
                        organisationlocationid = locId,
                        orgloctempid = orgLocTempIdHint ?? "",
                        templateid = siteDetail.locationdetail?.templateid ?? 0,
                        html = BuildErrorHtml("No Template Assigned", "No template has been assigned to this location."),
                        versionKey = $"empty-template:{locId}",
                    },
                };
            }

            var events = PublicTemplateContentRequirements.RequiresEvents(templateHtml)
                ? await eventService.Select(new EventSelectReq
                {
                    organisation_id = (int)orgId,
                    organisation_location_id = (int)locId,
                    is_public = true,
                    include_past = false,
                }) ?? new List<Event>()
                : new List<Event>();

            var facilities = siteDetail.facilities ?? new List<string>();
            var organisationDetail = new OrganisationDetail
            {
                organisationid = orgId,
                organisationlocationid = locId,
                organisationname = siteDetail.organisationdetail?.name ?? "",
                organisationtagline = siteDetail.organisationdetail?.tagline ?? "",
                organisationlogo = siteDetail.organisationdetail?.organisationlogo ?? 0,
                organisationnotes = siteDetail.organisationdetail?.notes ?? "",
                organisationlocationaddressline1 = siteDetail.locationdetail?.addressline1 ?? "",
                organisationlocationaddressline2 = siteDetail.locationdetail?.addressline2 ?? "",
                organisationlocationcity = siteDetail.locationdetail?.city ?? "",
                organisationlocationstate = siteDetail.locationdetail?.state ?? "",
                organisationlocationcountry = siteDetail.locationdetail?.country ?? "",
                organisationlocationpincode = siteDetail.locationdetail?.pincode ?? "",
                organisationlocationgooglelocation = siteDetail.locationdetail?.googlelocation ?? "",
                organisationlocationlatitude = siteDetail.locationdetail?.latitude ?? 0,
                organisationlocationlongitude = siteDetail.locationdetail?.longitude ?? 0,
            };

            return new PublicHtmlLoadContext
            {
                SiteDetail = siteDetail,
                Events = events,
                Facilities = facilities,
                OrganisationDetail = organisationDetail,
                TemplateHtml = templateHtml,
                VersionKey = BuildPublicHtmlVersionKey(siteDetail, events, templateHtml),
                OrgLocTempIdHint = orgLocTempIdHint ?? "",
                OrgId = orgId,
                LocId = locId,
                TemplateId = siteDetail.locationdetail?.templateid ?? 0,
            };
        }

        private static OrganisationTemplateResolveRes RenderPublicHtmlFromContext(
            PublicHtmlLoadContext context,
            string apiBaseUrl,
            string frontendBaseUrl)
        {
            var boundHtml = BindTemplate(
                context.TemplateHtml,
                context.SiteDetail!,
                context.OrganisationDetail!,
                apiBaseUrl,
                frontendBaseUrl,
                context.Events,
                context.Facilities);

            boundHtml = FinalizePublicHtml(
                boundHtml,
                apiBaseUrl,
                frontendBaseUrl,
                context.OrgId,
                context.OrganisationDetail?.organisationnotes ?? context.SiteDetail?.organisationdetail?.notes ?? "");

            return new OrganisationTemplateResolveRes
            {
                organisationid = context.OrgId,
                organisationlocationid = context.LocId,
                orgloctempid = context.OrgLocTempIdHint,
                templateid = context.TemplateId,
                html = boundHtml,
                versionKey = context.VersionKey,
                organisationname = context.OrganisationDetail?.organisationname ?? "",
            };
        }

        private async Task<OrganisationTemplateResolveRes> BuildPublicHtmlForLocationAsync(
            long locationId,
            string orgLocTempIdHint,
            string apiBaseUrl,
            string frontendBaseUrl)
        {
            var loaded = await LoadPublicHtmlContextAsync(locationId, orgLocTempIdHint);
            if (loaded.EarlyResponse != null)
            {
                return loaded.EarlyResponse;
            }

            return RenderPublicHtmlFromContext(loaded, apiBaseUrl, frontendBaseUrl);
        }

        private static string FormatPublicHtmlEtag(string versionKey)
        {
            var safe = (versionKey ?? "").Replace("\"", "");
            return $"\"{safe}\"";
        }

        private void ApplyPublicHtmlCacheHeaders(string versionKey)
        {
            Response.Headers.ETag = FormatPublicHtmlEtag(versionKey);
            Response.Headers.CacheControl = "private, max-age=0, must-revalidate";
        }

        private bool IsPublicHtmlNotModified(string versionKey)
        {
            var etag = FormatPublicHtmlEtag(versionKey);
            var ifNoneMatch = Request.Headers.IfNoneMatch.ToString();
            if (string.IsNullOrWhiteSpace(ifNoneMatch))
            {
                return false;
            }

            return ifNoneMatch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(value => string.Equals(value, etag, StringComparison.Ordinal));
        }

        /// <summary>
        /// Public so unit tests can assert ETag invalidation when template/services/rooms change.
        /// </summary>
        public static string BuildPublicHtmlVersionKey(
            Sitedetails site,
            IList<Event> events,
            string? templateHtml = null)
        {
            return PublicHtmlVersionKey.Build(site, events, templateHtml);
        }

        private static string BuildErrorHtml(string title, string message)
        {
            return $@"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><title>{title}</title>
<style>body{{font-family:Arial,sans-serif;margin:40px;text-align:center}}.error{{color:#dc2626;font-size:1.2rem}}</style>
</head><body><div class=""error""><h1>{title}</h1><p>{message}</p></div></body></html>";
        }

        public static string FinalizePublicHtml(
            string html,
            string apiBaseUrl,
            string frontendBaseUrl,
            long organisationId = 0,
            string organisationNotes = "")
        {
            var output = html ?? "";

            // Drop leftover handlebars so users never see raw tokens.
            output = Regex.Replace(output, @"\{\{#[^}]+\}\}", "");
            output = Regex.Replace(output, @"\{\{\/[^}]+\}\}", "");
            output = Regex.Replace(output, @"\{\{[^}]+\}\}", "");

            // Strip or replace placeholder About sections saved in older templates.
            output = Regex.Replace(
                output,
                @"<section\b[^>]*>[\s\S]*?(?:Write a short story about your business|Tell customers about your business|This text is saved in the template)[\s\S]*?</section>",
                m =>
                {
                    if (string.IsNullOrWhiteSpace(organisationNotes))
                    {
                        return "";
                    }
                    var safeNotes = System.Net.WebUtility.HtmlEncode(organisationNotes.Trim());
                    return Regex.Replace(
                        m.Value,
                        @"<p\b[^>]*>[\s\S]*?(?:Write a short story about your business|Tell customers about your business|This text is saved in the template)[\s\S]*?</p>",
                        $"<p class=\"az-muted\">{safeNotes}</p>",
                        RegexOptions.IgnoreCase);
                },
                RegexOptions.IgnoreCase);

            // Strip placeholder Customer A/B/C testimonial sections when no real reviews exist.
            output = Regex.Replace(
                output,
                @"<section\b[^>]*>[\s\S]*?Customer A[\s\S]*?Customer B[\s\S]*?</section>",
                "",
                RegexOptions.IgnoreCase);

            // Remove empty tel: and mailto: links so visitors never see dead links.
            output = Regex.Replace(
                output,
                @"<a\b[^>]*\bhref\s*=\s*[""'](?:tel|mailto):\s*[""'][^>]*>[\s\S]*?</a>",
                "",
                RegexOptions.IgnoreCase);

            // Clean up empty location/address artifacts (e.g. ", panruti/cuddalore" or "nature at .").
            output = Regex.Replace(output, @"(>)(\s*,\s*)+", "$1");
            output = Regex.Replace(output, @"\s+at\s*\.", ".");

            if (!string.IsNullOrWhiteSpace(frontendBaseUrl)
                && !string.Equals(apiBaseUrl, frontendBaseUrl, StringComparison.OrdinalIgnoreCase))
            {
                output = output.Replace(
                    $"{apiBaseUrl}/book-appointment/",
                    $"{frontendBaseUrl}/book-appointment/",
                    StringComparison.OrdinalIgnoreCase);
                output = output.Replace(
                    $"{apiBaseUrl}/user/events/",
                    $"{frontendBaseUrl}/user/events/",
                    StringComparison.OrdinalIgnoreCase);
                output = Regex.Replace(
                    output,
                    Regex.Escape(apiBaseUrl) + @"/book(\?|""|'|>)",
                    $"{frontendBaseUrl}/book$1",
                    RegexOptions.IgnoreCase);
            }

            // Normalize Files/Get URLs to absolute API host.
            output = Regex.Replace(
                output,
                @"https?:\/\/[^""'\s>]*\/api\/Files\/Get\?id=(\d+)",
                $"{apiBaseUrl}/api/Files/Get?id=$1",
                RegexOptions.IgnoreCase);
            output = Regex.Replace(
                output,
                @"(['""])\/api\/Files\/Get\?id=(\d+)\1",
                $"$1{apiBaseUrl}/api/Files/Get?id=$2$1",
                RegexOptions.IgnoreCase);

            output = Regex.Replace(output, @"<img\b[^>]*\bsrc\s*=\s*""\s*""[^>]*>", "", RegexOptions.IgnoreCase);
            output = Regex.Replace(output, @"<img\b[^>]*\bsrc\s*=\s*'\s*'[^>]*>", "", RegexOptions.IgnoreCase);

            output = Regex.Replace(
                output,
                @"<img\b(?![^>]*\bonerror\s*=)([^>]*\/api\/Files\/Get\?id=\d+[^>]*)>",
                @"<img$1 onerror=""this.style.display='none'"">",
                RegexOptions.IgnoreCase);

            var imgIndex = 0;
            output = Regex.Replace(
                output,
                @"<img\b",
                match =>
                {
                    imgIndex++;
                    return imgIndex == 1
                        ? "<img fetchpriority=\"high\" loading=\"eager\""
                        : "<img loading=\"lazy\"";
                },
                RegexOptions.IgnoreCase);

            var bookingScript = @"
<script>
(function () {
  function appointzaResolveMainAppOrigin() {
    try {
      if (window.parent && window.parent !== window && window.parent.__APPOINTZA_MAIN_ORIGIN__) {
        return window.parent.__APPOINTZA_MAIN_ORIGIN__;
      }
    } catch (_) {}
    var h = (window.location.hostname || '').toLowerCase();
    if (h === 'localhost' || h === '127.0.0.1' || (h.length > 10 && h.slice(-10) === '.localhost')) {
      var p = window.location.port || '8083';
      return window.location.protocol + '//localhost:' + p;
    }
    if (h === 'appointza.com' || (h.length > 14 && h.slice(-14) === '.appointza.com')) {
      return 'https://appointza.com';
    }
    return window.location.protocol + '//' + window.location.host;
  }
  function isGuestHospitalityBook(href) {
    try {
      var u = new URL(href, window.location.origin);
      return u.pathname === '/book';
    } catch (_) {
      return href.indexOf('/book?') !== -1 || href === '/book';
    }
  }
  function toPath(href) {
    try {
      var u = new URL(href, window.location.origin);
      return u.pathname + u.search + u.hash;
    } catch (_) {
      return href.indexOf('/') === 0 ? href : '/' + href;
    }
  }
  document.addEventListener('click', function (e) {
    var el = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (!el) return;
    var href = el.getAttribute('href') || '';
    var guestStay = isGuestHospitalityBook(href);
    var serviceOrEvent =
      href.indexOf('/book-appointment/') !== -1 ||
      href.indexOf('/user/events/') !== -1;
    if (!guestStay && !serviceOrEvent) return;
    e.preventDefault();
    var path = toPath(href);
    var mainOrigin = appointzaResolveMainAppOrigin();
    var bookingUrl = href.indexOf('http://') === 0 || href.indexOf('https://') === 0
      ? href
      : mainOrigin + path;
    if (window.parent && window.parent !== window) {
      window.parent.postMessage({ type: 'appointza:booking-nav', url: bookingUrl }, '*');
      return;
    }
    var token = null;
    try { token = localStorage.getItem('auth_token'); } catch (_) {}
    // Hospitality /book is guest checkout — do not force login.
    if (!token && !guestStay) {
      try { sessionStorage.setItem('appointza_auth_return', bookingUrl); } catch (_) {}
      window.location.href = mainOrigin + '/login?from=' + encodeURIComponent(bookingUrl);
      return;
    }
    window.location.href = bookingUrl;
  });
})();
</script>";

            if (output.IndexOf("</body>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                output = Regex.Replace(
                    output,
                    "</body>",
                    bookingScript + "\n</body>",
                    RegexOptions.IgnoreCase);
            }
            else
            {
                output += bookingScript;
            }

            output = StripEmptyDataSections(output);
            output = InjectScrolledHeaderContrastFix(output);
            output = PublicTemplateContactForm.Inject(output, organisationId, apiBaseUrl);

            return output;
        }

        private static string InjectScrolledHeaderContrastFix(string html)
        {
            if (string.IsNullOrEmpty(html) || html.Contains("appointza-scrolled-header-fix", StringComparison.OrdinalIgnoreCase))
                return html;

            const string snippet = @"<style id=""appointza-scrolled-header-fix"">
section[id] { scroll-margin-top: 88px; }
header.az-header-scrolled, nav.az-header-scrolled {
  background: rgba(15, 23, 42, 0.94) !important;
  backdrop-filter: blur(10px) !important;
  -webkit-backdrop-filter: blur(10px) !important;
  box-shadow: 0 2px 14px rgba(0, 0, 0, 0.16) !important;
  color: #ffffff !important;
  z-index: 1000 !important;
}
header.az-header-scrolled a:not([class*=""btn""]):not([class*=""cta""]),
header.az-header-scrolled span,
header.az-header-scrolled h1,
header.az-header-scrolled h2,
nav.az-header-scrolled a:not([class*=""btn""]):not([class*=""cta""]),
nav.az-header-scrolled span {
  color: #ffffff !important;
}
</style>
<script>
(function(){
  function isTransparentBg(bg){
    if(!bg || bg === 'transparent') return true;
    var m = bg.match(/rgba?(s*d+s*,s*d+s*,s*d+(?:s*,s*([0-9.]+))?s*)/i);
    if(!m) return false;
    return m[1] !== undefined && parseFloat(m[1]) < 0.7;
  }
  function init(){
    var headers = Array.prototype.slice.call(document.querySelectorAll('header, nav')).filter(function(el){
      var cs = window.getComputedStyle(el);
      return (cs.position === 'fixed' || cs.position === 'sticky') && isTransparentBg(cs.backgroundColor);
    });
    if(!headers.length) return;
    function update(){
      var scrolled = window.scrollY > 24;
      headers.forEach(function(el){ el.classList.toggle('az-header-scrolled', scrolled); });
    }
    update();
    window.addEventListener('scroll', update, { passive: true });
  }
  if(document.readyState === 'loading'){ document.addEventListener('DOMContentLoaded', init); } else { init(); }
})();
</script>";

            var bodyEnd = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            return bodyEnd >= 0
                ? html.Insert(bodyEnd, snippet)
                : html + snippet;
        }

        [HttpPost("ResolveTemplateBySubdomain")]
        public async Task<ActionResult<ActionRes<OrganisationTemplateResolveRes>>> ResolveTemplateBySubdomain(
            ActionReq<OrganisationTemplateResolveReq> req)
        {
            ActionRes<OrganisationTemplateResolveRes> result = new ActionRes<OrganisationTemplateResolveRes>();

            if (req?.item == null)
            {
                return BadRequest("Missing request payload.");
            }

            var customUrl = (req.item.customUrl ?? "").Trim();
            if (string.IsNullOrEmpty(customUrl))
            {
                return BadRequest("customUrl is required.");
            }

            var publicSite = await organisationLocationService.ResolvePublicSiteByCustomUrl(customUrl);
            if (publicSite == null || publicSite.id <= 0)
            {
                result.item = null;
                return Ok(result);
            }

            // Prefer SPA route /template/{orgloctempid} — same renderer as direct booking links.
            // Skip a second org join when the GUID is already known (title comes from GetPublicHtml).
            if (!string.IsNullOrWhiteSpace(publicSite.orgloctempid))
            {
                result.item = new OrganisationTemplateResolveRes
                {
                    organisationid = publicSite.organisationid,
                    organisationlocationid = publicSite.id,
                    orgloctempid = publicSite.orgloctempid.Trim(),
                    templateid = publicSite.templateid,
                };
                return Ok(result);
            }

            var organisationDetail = await organisationService.GetOrganisationByCustomUrl(customUrl);

            if (organisationDetail == null || organisationDetail.organisationlocationid <= 0)
            {
                result.item = new OrganisationTemplateResolveRes
                {
                    organisationid = publicSite.organisationid,
                    organisationlocationid = publicSite.id,
                    templateid = publicSite.templateid,
                    organisationname = organisationDetail?.organisationname ?? "",
                };
                return Ok(result);
            }

            var siteDetails = await organisationsiteService.GetSiteDetails(organisationDetail.organisationlocationid);
            if (siteDetails == null || siteDetails.Count == 0)
            {
                result.item = new OrganisationTemplateResolveRes
                {
                    organisationid = publicSite.organisationid,
                    organisationlocationid = publicSite.id,
                    templateid = publicSite.templateid,
                };
                return Ok(result);
            }

            var siteDetail = siteDetails[0];

            var templateHtml = siteDetail.template_html ?? "";
            if (string.IsNullOrWhiteSpace(templateHtml) && siteDetail.locationdetail?.templateid > 0)
            {
                var templateId = siteDetail.locationdetail.templateid;
                var templateItems = await referenceValueService.Select(new ReferenceValueSelectReq
                {
                    id = templateId,
                    referencetypeid = 0,
                    organisationid = 0,
                    parentid = 0
                });

                if (templateItems != null && templateItems.Count > 0)
                {
                    templateHtml = templateItems[0].description ?? "";
                }
            }

            if (string.IsNullOrWhiteSpace(templateHtml))
            {
                result.item = new OrganisationTemplateResolveRes
                {
                    organisationid = organisationDetail.organisationid,
                    organisationlocationid = organisationDetail.organisationlocationid,
                    orgloctempid = publicSite.orgloctempid?.Trim() ?? "",
                    templateid = publicSite.templateid > 0 ? publicSite.templateid : (siteDetail.locationdetail?.templateid ?? 0),
                    html = ""
                };
                return Ok(result);
            }

            var apiBaseUrl = PublicRequestOrigin.From(Request);
            var frontendBaseUrl = Request.Headers["Origin"].FirstOrDefault() ?? apiBaseUrl;
            var events = await eventService.Select(new EventSelectReq
                {
                    organisation_id = (int)organisationDetail.organisationid,
                    organisation_location_id = (int)organisationDetail.organisationlocationid,
                    is_public = true
                }) ?? new List<Event>();

            var locId = organisationDetail.organisationlocationid;
            if (siteDetail.orgnaisatinservice != null && locId > 0)
            {
                siteDetail.orgnaisatinservice = siteDetail.orgnaisatinservice
                    .Where(s => s.organisationlocationid == 0 || s.organisationlocationid == locId)
                    .ToList();
            }

            var facilities = siteDetail.facilities ?? new List<string>();

            var boundHtml = BindTemplate(templateHtml, siteDetail, organisationDetail, apiBaseUrl, frontendBaseUrl, events, facilities);
            boundHtml = FinalizePublicHtml(
                boundHtml,
                apiBaseUrl,
                frontendBaseUrl,
                organisationDetail.organisationid,
                organisationDetail.organisationnotes ?? siteDetail.organisationdetail?.notes ?? "");

            result.item = new OrganisationTemplateResolveRes
            {
                organisationid = organisationDetail.organisationid,
                organisationlocationid = organisationDetail.organisationlocationid,
                orgloctempid = publicSite.orgloctempid?.Trim() ?? "",
                templateid = publicSite.templateid > 0 ? publicSite.templateid : (siteDetail.locationdetail?.templateid ?? 0),
                html = boundHtml
            };

            return Ok(result);
        }

        public static string BindTemplate(
            string templateHtml,
            Sitedetails siteDetail,
            OrganisationDetail organisationDetail,
            string apiBaseUrl,
            string frontendBaseUrl,
            IList<Event> events,
            IList<string> facilities)
        {
            var html = templateHtml ?? "";

            html = html.Replace("{{environment.baseurl}}", apiBaseUrl);
            html = html.Replace("{{environment.uiBaseUrl}}", frontendBaseUrl);

            var organisationName = PublicSiteDisplay.PreferDisplayName(
                siteDetail.organisationdetail?.name ?? organisationDetail?.organisationname,
                siteDetail.locationdetail?.name);
            var organisationTagline = siteDetail.organisationdetail?.tagline ?? organisationDetail?.organisationtagline ?? "";
            var organisationLogo = siteDetail.organisationdetail?.organisationlogo ?? organisationDetail?.organisationlogo ?? 0;
            var organisationNotes = siteDetail.organisationdetail?.notes ?? organisationDetail?.organisationnotes ?? "";

            var (address1, address2) = PublicSiteDisplay.DeduplicateAddress(
                siteDetail.locationdetail?.addressline1 ?? organisationDetail?.organisationlocationaddressline1,
                siteDetail.locationdetail?.addressline2 ?? organisationDetail?.organisationlocationaddressline2);
            var city = siteDetail.locationdetail?.city ?? organisationDetail?.organisationlocationcity ?? "";
            var state = siteDetail.locationdetail?.state ?? organisationDetail?.organisationlocationstate ?? "";
            var pincode = siteDetail.locationdetail?.pincode ?? organisationDetail?.organisationlocationpincode ?? "";
            var country = siteDetail.locationdetail?.country ?? organisationDetail?.organisationlocationcountry ?? "";
            var googleLocation = siteDetail.locationdetail?.googlelocation ?? organisationDetail?.organisationlocationgooglelocation ?? "";

            html = html.Replace("{{organisationdetail.name}}", organisationName);
            html = html.Replace("{{organisationdetail.tagline}}", organisationTagline);
            html = html.Replace("{{organisationdetail.organisationlogo}}", organisationLogo.ToString());
            var organisationLogoUrl = organisationLogo > 0
                ? $"{apiBaseUrl}/api/Files/Get?id={organisationLogo}"
                : "";
            html = html.Replace("{{ORGANISATION_LOGO_URL}}", organisationLogoUrl);
            html = html.Replace("{{organisationdetail.notes}}", organisationNotes);
            html = html.Replace("{{organisation.notes}}", organisationNotes);
            html = html.Replace("{{OrganisationNotes}}", organisationNotes);
            html = ApplyConditionalSection(html, "{{#organisationtagline}}", "{{/organisationtagline}}", !string.IsNullOrWhiteSpace(organisationTagline));
            html = ApplyConditionalSection(html, "{{#organisationnotes}}", "{{/organisationnotes}}", !string.IsNullOrWhiteSpace(organisationNotes));
            var gstNumber = siteDetail.organisationdetail?.gstnumber ?? "";
            html = html.Replace("{{organisationdetail.gstnumber}}", gstNumber);
            html = ApplyConditionalSection(html, "{{#gstnumber}}", "{{/gstnumber}}", !string.IsNullOrWhiteSpace(gstNumber));
            var mobile = (siteDetail.locationdetail?.whatsapp_mobile ?? "").Trim();
            var email = (siteDetail.locationdetail?.email ?? "").Trim();
            var latitude = siteDetail.locationdetail?.latitude.ToString() ?? "";
            var longitude = siteDetail.locationdetail?.longitude.ToString() ?? "";

            html = html.Replace("{{locationdetail.addressline1}}", address1);
            html = html.Replace("{{locationdetail.addressline2}}", address2);
            html = html.Replace("{{locationdetail.city}}", city);
            html = html.Replace("{{locationdetail.state}}", state);
            html = html.Replace("{{locationdetail.pincode}}", pincode);
            html = html.Replace("{{locationdetail.country}}", country);
            html = html.Replace("{{locationdetail.googlelocation}}", googleLocation);
            html = html.Replace("{{locationdetail.mobile}}", mobile);
            html = html.Replace("{{locationdetail.email}}", email);
            html = html.Replace("{{locationdetail.latitude}}", latitude);
            html = html.Replace("{{locationdetail.longitude}}", longitude);
            var servicesCount = siteDetail.orgnaisatinservice?.Count ?? 0;
            var roomsCount = (siteDetail.hospitality_rooms ?? []).Count(r => r.isactive
                && !string.Equals(r.status, "maintenance", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(r.status, "blocked", StringComparison.OrdinalIgnoreCase));
            var eventsCount = (events ?? []).Count;
            var bookNowUrl = $"{frontendBaseUrl}/book-appointment/{organisationDetail?.organisationid ?? 0}/{organisationDetail?.organisationlocationid ?? 0}";
            var stayBookUrl = $"{frontendBaseUrl}/book?organisationId={organisationDetail?.organisationid ?? 0}&locationId={organisationDetail?.organisationlocationid ?? 0}";
            var defaultBookTarget = servicesCount > 0 || roomsCount == 0
                ? bookNowUrl
                : stayBookUrl;
            // Replace dead #booking anchors when no section id="booking" exists in the template
            if (!Regex.IsMatch(html, @"id\s*=\s*[""']booking[""']", RegexOptions.IgnoreCase))
            {
                html = Regex.Replace(
                    html,
                    @"href\s*=\s*([""'])#booking\1",
                    m => $"href={m.Groups[1].Value}{defaultBookTarget}{m.Groups[1].Value}",
                    RegexOptions.IgnoreCase);
            }
            html = html.Replace("{{BOOKNOWURL}}", bookNowUrl);
            html = html.Replace("{{STAY_BOOK_URL}}", stayBookUrl);
            html = html.Replace("{{currentyear}}", DateTime.Now.Year.ToString());
            html = html.Replace("{{organizationemail}}", email);
            html = html.Replace("{{organisationemail}}", email);

            // Conditional sections — render inner content only when data exists
            html = ApplyConditionalSection(html, "{{#hasphone}}", "{{/hasphone}}", !string.IsNullOrWhiteSpace(mobile));
            html = ApplyConditionalSection(html, "{{#hasemail}}", "{{/hasemail}}", !string.IsNullOrWhiteSpace(email));
            html = ApplyConditionalSection(html, "{{#hasabout}}", "{{/hasabout}}", !string.IsNullOrWhiteSpace(organisationNotes));
            html = ApplyConditionalSection(html, "{{#addressline2}}", "{{/addressline2}}", !string.IsNullOrWhiteSpace(address2));
            html = ApplyConditionalSection(html, "{{#country}}", "{{/country}}", !string.IsNullOrWhiteSpace(country));
            html = ApplyConditionalSection(html, "{{#googlemaps}}", "{{/googlemaps}}", !string.IsNullOrWhiteSpace(googleLocation));
            html = ApplyConditionalSection(html, "{{#coordinates}}", "{{/coordinates}}", siteDetail.locationdetail?.latitude != 0 || siteDetail.locationdetail?.longitude != 0);
            html = html.Replace("{{#customurl}}", "").Replace("{{/customurl}}", "");

            // Organization logo conditional section
            html = ApplyConditionalSection(html, "{{#organizationlogo}}", "{{/organizationlogo}}", organisationLogo > 0);

            // Location videos ({{#locationvideos}}...{{/locationvideos}})
            var locationVideos = (siteDetail.locationdetail?.attributes?.video_urls ?? new List<string>())
                .Where(url => !string.IsNullOrWhiteSpace(BuildVideoEmbedUrl(url)))
                .Take(12)
                .ToList();
            html = ApplyConditionalSection(html, "{{#haslocationvideos}}", "{{/haslocationvideos}}", locationVideos.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#locationvideos}}",
                "{{/locationvideos}}",
                locationVideos,
                (loop, videoUrl) => loop
                    .Replace("{{LOCATION_VIDEO_EMBED_URL}}", BuildVideoEmbedUrl(videoUrl))
                    .Replace("{{LOCATION_VIDEO_URL}}", videoUrl)
                    .Replace("{{location_video_url}}", videoUrl));

            // Location images ({{#locationimages}}...{{/locationimages}})
            var locationImages = siteDetail.locationdetail?.images ?? new List<long>();
            html = ApplyConditionalSection(html, "{{#haslocationimages}}", "{{/haslocationimages}}", locationImages.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#locationimages}}",
                "{{/locationimages}}",
                locationImages,
                (loop, imageId) =>
                {
                    var id = imageId;
                    var imageUrl = id > 0 ? $"{apiBaseUrl}/api/Files/Get?id={id}" : "";
                    return loop
                        .Replace("/api/Files/Get?id={{location_image_id}}", imageUrl)
                        .Replace("{{LOCATION_IMAGE_URL}}", imageUrl)
                        .Replace("{{location_image_id}}", id > 0 ? imageUrl : "");
                });

            // Services ({{#orgnaisatinservice}}...{{/orgnaisatinservice}})
            var services = siteDetail.orgnaisatinservice ?? new List<OrganisationServices>();
            html = ApplyConditionalSection(html, "{{#hasservices}}", "{{/hasservices}}", services.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#orgnaisatinservice}}",
                "{{/orgnaisatinservice}}",
                services,
                (loop, service) =>
                {
                    var orgId = organisationDetail?.organisationid ?? 0;
                    var locId = organisationDetail?.organisationlocationid ?? 0;
                    var serviceBookUrl = service.id > 0
                        ? $"{frontendBaseUrl}/book-appointment/{orgId}/{locId}?serviceId={service.id}"
                        : $"{frontendBaseUrl}/book-appointment/{orgId}/{locId}";
                    var formattedDuration = FormatServiceDuration(service.timetaken);
                    var serviceTemplate = loop
                        .Replace("{{Servicename}}", service.Servicename ?? "")
                        .Replace("{{prize}}", service.prize.ToString())
                        .Replace("{{timetaken}} mins", formattedDuration)
                        .Replace("{{timetaken}} min", formattedDuration)
                        .Replace("{{timetaken}}", formattedDuration)
                        .Replace("{{notes}}", service.notes ?? "")
                        .Replace("{{service_id}}", service.id.ToString())
                        .Replace("{{SERVICE_BOOK_URL}}", serviceBookUrl);

                    var serviceImageId = service.attributes?.ImageIds?.FirstOrDefault(id => id > 0) ?? 0;
                    var serviceImageUrl = serviceImageId > 0
                        ? $"{apiBaseUrl}/api/Files/Get?id={serviceImageId}"
                        : "";

                    // Only replace the id in Files/Get paths — a full URL here doubles the host
                    // after {{environment.baseurl}} has already been applied.
                    if (serviceImageId > 0)
                    {
                        serviceTemplate = serviceTemplate.Replace(
                            "/api/Files/Get?id={{service_image_id}}",
                            $"/api/Files/Get?id={serviceImageId}");
                    }

                    serviceTemplate = ApplyConditionalSection(
                        serviceTemplate,
                        "{{#service_image_id}}",
                        "{{/service_image_id}}",
                        serviceImageId > 0);
                    serviceTemplate = serviceTemplate
                        .Replace("{{SERVICE_IMAGE_URL}}", serviceImageUrl)
                        .Replace("{{service_image_id}}", serviceImageId > 0 ? serviceImageUrl : "");
                    return serviceTemplate;
                });

            // Service timings ({{#OrganisationServiceTiming}}...{{/OrganisationServiceTiming}})
            var timings = siteDetail.OrganisationServiceTiming ?? new List<OrganisationServiceTiming>();
            var dayNames = new[] { "", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
            html = ApplyConditionalSection(html, "{{#hastimings}}", "{{/hastimings}}", timings.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#OrganisationServiceTiming}}",
                "{{/OrganisationServiceTiming}}",
                timings,
                (loop, timing) =>
                {
                    var dayIndex = (int)Math.Max(0, Math.Min(7, timing.day_of_week));
                    return loop
                        .Replace("{{day_name}}", dayNames[dayIndex])
                        .Replace("{{day_of_week}}", timing.day_of_week.ToString())
                        .Replace("{{start_time}}", timing.start_time.ToString("hh\\:mm"))
                        .Replace("{{end_time}}", timing.end_time.ToString("hh\\:mm"));
                });

            // Handle {{#if locationdetail.images}} ... {{/if}} blocks (used by UI templates)
            if (locationImages.Count > 0)
            {
                var imagesHtml = locationImages.Count == 1
                    ? $"<div class=\"single-image-container\"><img src=\"{apiBaseUrl}/api/Files/Get?id={locationImages[0]}\" alt=\"Location Image\" class=\"single-image\"></div>"
                    : $"<div class=\"image-gallery\">{string.Join("", locationImages.Select(id => $"<img src=\"{apiBaseUrl}/api/Files/Get?id={id}\" alt=\"Location Image\" class=\"gallery-image\">"))}</div>";

                html = Regex.Replace(html, "\\{\\{#if locationdetail\\.images\\}\\}[\\s\\S]*?\\{\\{/if\\}\\}", imagesHtml);
            }
            else
            {
                html = Regex.Replace(html, "\\{\\{#if locationdetail\\.images\\}\\}[\\s\\S]*?\\{\\{/if\\}\\}", "");
            }

            // Events wrapper and loop ({{#hasevents}}...{{/hasevents}} and {{#events}}...{{/events}})
            html = ApplyConditionalSection(html, "{{#hasevents}}", "{{/hasevents}}", events != null && events.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#events}}",
                "{{/events}}",
                events ?? new List<Event>(),
                (loop, evt) =>
                {
                    var formattedEventDate = FormatEventDateLabel(evt);
                    var formattedEventTime = FormatEventTimeRange(evt);
                    var formattedSchedule = FormatEventSchedule(formattedEventDate, formattedEventTime);
                    var isFreeEvent = evt.entry_amount <= 0;
                    var formattedAmount = isFreeEvent
                        ? "Free"
                        : (evt.entry_amount % 1 == 0
                            ? ((long)evt.entry_amount).ToString(System.Globalization.CultureInfo.InvariantCulture)
                            : evt.entry_amount.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));

                    var eventTemplate = loop
                        .Replace("{{event_name}}", evt.event_name ?? "")
                        .Replace("{{event_date}}", evt.event_date?.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? formattedEventDate)
                        .Replace("{{from_date}}", evt.from_date?.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? formattedEventDate)
                        .Replace("{{to_date}}", evt.to_date?.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "")
                        .Replace("{{start_time}}", FormatTime12h(ResolveEventStartTime(evt)))
                        .Replace("{{end_time}}", FormatTime12h(ResolveEventEndTime(evt)))
                        .Replace("{{event_time}}", formattedEventTime)
                        .Replace("{{event_schedule}}", formattedSchedule)
                        .Replace("{{remainingslot}}", evt.remainingslot.ToString())
                        .Replace("{{description}}", evt.description ?? "")
                        .Replace("{{status}}", evt.status ?? "");

                    if (isFreeEvent)
                    {
                        eventTemplate = eventTemplate
                            .Replace("₹{{entry_amount}}", "Free")
                            .Replace("₹ {{entry_amount}}", "Free")
                            .Replace("Rs. {{entry_amount}}", "Free")
                            .Replace("Rs.{{entry_amount}}", "Free")
                            .Replace("INR {{entry_amount}}", "Free");
                    }
                    eventTemplate = eventTemplate.Replace("{{entry_amount}}", formattedAmount);

                    // Inject event date & time when the saved template omits schedule tokens or date rendered empty.
                    var hasScheduleToken = loop.Contains("{{event_schedule}}", StringComparison.OrdinalIgnoreCase)
                        || loop.Contains("{{event_time}}", StringComparison.OrdinalIgnoreCase)
                        || loop.Contains("{{start_time}}", StringComparison.OrdinalIgnoreCase);
                    var hasRenderedDate = !string.IsNullOrWhiteSpace(formattedEventDate)
                        && eventTemplate.Contains(formattedEventDate, StringComparison.OrdinalIgnoreCase);
                    var hasRenderedTime = !string.IsNullOrWhiteSpace(formattedEventTime)
                        && eventTemplate.Contains(formattedEventTime, StringComparison.OrdinalIgnoreCase);
                    var scheduleToInject = !hasRenderedDate && !hasRenderedTime
                        ? formattedSchedule
                        : (!hasRenderedDate ? formattedEventDate : (!hasRenderedTime ? formattedEventTime : ""));
                    if ((!hasScheduleToken || !hasRenderedDate) && !string.IsNullOrWhiteSpace(scheduleToInject))
                    {
                        var safeSchedule = System.Net.WebUtility.HtmlEncode(scheduleToInject);
                        var scheduleMarkup = $"<p class=\"appointza-event-schedule\">{safeSchedule}</p>";
                        var injectedSchedule = Regex.Replace(
                            eventTemplate,
                            @"(</h[1-6]>)",
                            $"$1{scheduleMarkup}",
                            RegexOptions.IgnoreCase);
                        eventTemplate = injectedSchedule != eventTemplate
                            ? injectedSchedule
                            : scheduleMarkup + eventTemplate;
                    }

                    var eventImageId = evt.images?.ImageIds?.FirstOrDefault() ?? 0;
                    var eventImageUrl = eventImageId > 0
                        ? $"{apiBaseUrl}/api/Files/Get?id={eventImageId}"
                        : "";

                    // AI/custom templates often omit image markup — inject when photo exists.
                    if (eventImageId > 0
                        && loop.IndexOf("event_image", StringComparison.OrdinalIgnoreCase) < 0
                        && loop.IndexOf("EVENT_IMAGE", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        var img =
                            $"<img class=\"event-card-image\" src=\"{eventImageUrl}\" alt=\"\" loading=\"lazy\" style=\"width:100%;max-height:220px;object-fit:cover;border-radius:12px;margin-bottom:0.75rem;\" />";
                        var injected = System.Text.RegularExpressions.Regex.Replace(
                            eventTemplate,
                            @"<(article|div)([^>]*class=[""'][^""']*event-card[^""']*[""'][^>]*)>",
                            $"<$1$2>{img}",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (injected == eventTemplate)
                        {
                            injected = System.Text.RegularExpressions.Regex.Replace(
                                eventTemplate,
                                @"<(article|div)(\b[^>]*)>",
                                $"<$1$2>{img}",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        }
                        eventTemplate = injected;
                    }

                    eventTemplate = ApplyConditionalSection(
                        eventTemplate,
                        "{{#event_image_id}}",
                        "{{/event_image_id}}",
                        eventImageId > 0);
                    // Support both styles:
                    // 1) {{environment.baseurl}}/api/Files/Get?id={{event_image_id}} → keep host, swap id
                    // 2) src="{{event_image_id}}" (expects full URL)
                    if (eventImageId > 0)
                    {
                        eventTemplate = eventTemplate.Replace(
                            "/api/Files/Get?id={{event_image_id}}",
                            $"/api/Files/Get?id={eventImageId}");
                    }

                    eventTemplate = eventTemplate.Replace(
                        "{{event_image_id}}",
                        eventImageUrl);

                    eventTemplate = eventTemplate.Replace(
                        "{{event_image_url}}",
                        eventImageUrl);

                    eventTemplate = eventTemplate.Replace(
                        "{{EVENT_IMAGE_URL}}",
                        eventImageUrl);

                    eventTemplate = eventTemplate.Replace(
                        "{{EVENTBOOKURL}}",
                        $"{frontendBaseUrl}/user/events/{evt.id}/book");

                    var hasToDate = evt.to_date.HasValue;
                    eventTemplate = ApplyConditionalSection(
                        eventTemplate,
                        "{{#to_date}}",
                        "{{/to_date}}",
                        hasToDate);

                    return eventTemplate;
                });

            // Facilities loop ({{#facilities}}...{{/facilities}})
            var facilityList = facilities ?? new List<string>();
            html = ApplyConditionalSection(html, "{{#hasfacilities}}", "{{/hasfacilities}}", facilityList.Count > 0);
            html = ApplyLoopSection(
                html,
                "{{#facilities}}",
                "{{/facilities}}",
                facilityList,
                (loop, facility) =>
                {
                    return loop.Replace("{{facility_displaytext}}", facility ?? "");
                });

            html = BindHospitalitySections(
                html,
                siteDetail,
                organisationDetail?.organisationid ?? 0,
                organisationDetail?.organisationlocationid ?? 0,
                apiBaseUrl,
                frontendBaseUrl);

            html = AppendMissingOfferingSections(
                html,
                siteDetail,
                events ?? new List<Event>(),
                organisationDetail?.organisationid ?? 0,
                organisationDetail?.organisationlocationid ?? 0,
                frontendBaseUrl);

            html = PublicSiteDisplay.ApplyPublicHtmlFixes(
                html,
                stayBookUrl,
                roomsCount > 0,
                siteDetail.hospitality_profile?.cancellation_policy ?? "",
                siteDetail.hospitality_profile?.payment_policy ?? "",
                (siteDetail.locationdetail?.whatsapp_mobile ?? "").Trim(),
                (siteDetail.locationdetail?.email ?? "").Trim(),
                address1,
                address2);

            return html;
        }

        /// <summary>
        /// Templates without a {{#guest_services}} block still show "Guest services" when the
        /// property has active add-ons. Inserted before the footer (or end of body).
        /// </summary>
        private static string AppendGuestServicesFallback(string html, List<HospitalityGuestService> services, string apiBaseUrl)
        {
            if (string.IsNullOrEmpty(html) || services.Count == 0)
                return html;
            if (html.Contains("appointza-guest-services-section", StringComparison.OrdinalIgnoreCase)
                || html.Contains("id=\"guest-services\"", StringComparison.OrdinalIgnoreCase)
                || html.Contains("data-appointza-guest-services-fallback", StringComparison.OrdinalIgnoreCase))
                return html;

            var sb = new System.Text.StringBuilder();
            sb.Append("<section id=\"guest-services\" data-appointza-guest-services-fallback=\"1\" style=\"padding:2.5rem 1rem;background:#ffffff;border-top:1px solid #eef1f5;\">");
            sb.Append("<div style=\"max-width:1100px;margin:0 auto;\">");
            sb.Append("<h2 style=\"text-align:center;margin:0 0 1.25rem;font-size:1.6rem;\">Guest services</h2>");
            sb.Append("<div style=\"display:grid;gap:0.9rem;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));\">");
            foreach (var svc in services)
            {
                var imgUrl = ResolveHospitalityMediaUrl(svc.image_url, apiBaseUrl, "");
                var formattedPrice = FormatGuestServicePrice(svc.price, out _);
                sb.Append("<article style=\"background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;overflow:hidden;\">");
                if (!string.IsNullOrWhiteSpace(imgUrl))
                {
                    sb.Append($"<img src=\"{System.Net.WebUtility.HtmlEncode(imgUrl)}\" alt=\"{System.Net.WebUtility.HtmlEncode(svc.name ?? "")}\" loading=\"lazy\" onerror=\"this.style.display='none'\" style=\"width:100%;height:150px;object-fit:cover;display:block;\" />");
                }
                sb.Append("<div style=\"padding:0.9rem 1rem;\">");
                if (!string.IsNullOrWhiteSpace(svc.icon) || !string.IsNullOrWhiteSpace(svc.category))
                {
                    sb.Append("<div style=\"font-size:0.8rem;font-weight:600;color:#2563eb;margin-bottom:0.25rem;\">");
                    if (!string.IsNullOrWhiteSpace(svc.icon))
                        sb.Append(System.Net.WebUtility.HtmlEncode(svc.icon)).Append(' ');
                    var publicCategory = PublicSiteDisplay.PublicCategory(svc.category);
                    if (!string.IsNullOrWhiteSpace(publicCategory))
                        sb.Append(System.Net.WebUtility.HtmlEncode(publicCategory));
                    sb.Append("</div>");
                }
                sb.Append("<div style=\"font-weight:600;\">")
                  .Append(System.Net.WebUtility.HtmlEncode(svc.name ?? ""))
                  .Append("</div>");
                sb.Append("<div style=\"font-weight:700;color:#0f172a;font-size:0.9rem;margin-top:0.25rem;\">")
                  .Append(System.Net.WebUtility.HtmlEncode(formattedPrice))
                  .Append("</div>");
                if (!string.IsNullOrWhiteSpace(svc.description))
                {
                    sb.Append("<div style=\"color:#475569;font-size:0.85rem;margin-top:0.3rem;\">")
                      .Append(System.Net.WebUtility.HtmlEncode(svc.description))
                      .Append("</div>");
                }
                sb.Append("</div></article>");
            }
            sb.Append("</div></div></section>");

            var footer = html.LastIndexOf("<footer", StringComparison.OrdinalIgnoreCase);
            if (footer >= 0)
                return html[..footer] + sb + html[footer..];
            var body = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (body >= 0)
                return html[..body] + sb + html[body..];
            return html + sb;
        }

        private static string FormatGuestServicePrice(string? rawPrice, out bool isNumericPrice)
        {
            var trimmed = (rawPrice ?? "").Trim();
            var stripped = Regex.Replace(trimmed, @"^(?:₹|Rs\.?|INR)\s*", "", RegexOptions.IgnoreCase).Trim();
            var normalized = stripped.Replace(",", "");
            if (decimal.TryParse(normalized, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var numeric) && numeric > 0)
            {
                isNumericPrice = true;
                return "₹" + numeric.ToString("#,##0.##", System.Globalization.CultureInfo.GetCultureInfo("en-IN"));
            }
            isNumericPrice = false;
            return !string.IsNullOrEmpty(stripped) && stripped != "0" ? stripped : "Complimentary";
        }

        /// <summary>
        /// Templates without a {{#nearby_places}} block still show "What's nearby" when the
        /// location has visible nearby places. Inserted before the footer (or end of body).
        /// </summary>
        private static string AppendNearbyPlacesFallback(string html, List<HospitalityNearbyPlace> places, string apiBaseUrl)
        {
            if (string.IsNullOrEmpty(html) || places.Count == 0)
                return html;
            if (html.Contains("appointza-nearby-section", StringComparison.OrdinalIgnoreCase)
                || html.Contains("id=\"nearby\"", StringComparison.OrdinalIgnoreCase)
                || html.Contains("data-appointza-nearby-fallback", StringComparison.OrdinalIgnoreCase))
                return html;

            var sb = new System.Text.StringBuilder();
            sb.Append("<section id=\"nearby\" data-appointza-nearby-fallback=\"1\" style=\"padding:2.5rem 1rem;background:#f8fafc;\">");
            sb.Append("<div style=\"max-width:1100px;margin:0 auto;\">");
            sb.Append("<h2 style=\"text-align:center;margin:0 0 1.25rem;font-size:1.6rem;\">What&#39;s nearby</h2>");
            sb.Append("<div style=\"display:grid;gap:0.9rem;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));\">");
            foreach (var place in places)
            {
                var meta = string.Join(" \u00B7 ", new[]
                {
                    PublicSiteDisplay.PublicCategory(place.category),
                    PublicSiteDisplay.FormatDistance(place.distance),
                    PublicSiteDisplay.FormatTravelTime(place.travel_time),
                }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => System.Net.WebUtility.HtmlEncode(x.Trim())));
                var imgUrl = ResolveHospitalityMediaUrl(place.image_url, apiBaseUrl, "");
                sb.Append("<article style=\"background:#fff;border:1px solid #e2e8f0;border-radius:12px;padding:0.9rem 1rem;\">");
                if (!string.IsNullOrWhiteSpace(imgUrl))
                {
                    sb.Append($"<img src=\"{System.Net.WebUtility.HtmlEncode(imgUrl)}\" alt=\"{System.Net.WebUtility.HtmlEncode(place.name ?? "")}\" loading=\"lazy\" onerror=\"this.style.display='none'\" style=\"width:100%;height:140px;object-fit:cover;border-radius:8px;margin-bottom:0.65rem;\" />");
                }
                sb.Append("<div style=\"font-size:1.3rem;line-height:1;\">")
                  .Append(System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(place.icon) ? "\U0001F4CD" : place.icon))
                  .Append("</div>");
                sb.Append("<div style=\"font-weight:600;margin-top:0.35rem;\">")
                  .Append(System.Net.WebUtility.HtmlEncode(place.name ?? ""))
                  .Append("</div>");
                if (meta.Length > 0)
                    sb.Append("<div style=\"color:#64748b;font-size:0.85rem;margin-top:0.2rem;\">").Append(meta).Append("</div>");
                if (!string.IsNullOrWhiteSpace(place.note))
                    sb.Append("<div style=\"color:#475569;font-size:0.85rem;margin-top:0.25rem;\">")
                      .Append(System.Net.WebUtility.HtmlEncode(place.note))
                      .Append("</div>");
                sb.Append("</article>");
            }
            sb.Append("</div></div></section>");

            var footer = html.LastIndexOf("<footer", StringComparison.OrdinalIgnoreCase);
            if (footer >= 0)
                return html[..footer] + sb + html[footer..];
            var body = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (body >= 0)
                return html[..body] + sb + html[body..];
            return html + sb;
        }
        private static string BindHospitalitySections(
            string templateHtml,
            Sitedetails siteDetail,
            long organisationId,
            long locationId,
            string apiBaseUrl,
            string frontendBaseUrl)
        {
            var html = templateHtml ?? "";
            var profile = siteDetail.hospitality_profile;
            var rooms = (siteDetail.hospitality_rooms ?? []).Where(r => r.isactive
                && !string.Equals(r.status, "maintenance", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(r.status, "blocked", StringComparison.OrdinalIgnoreCase)).ToList();
            var packages = (profile?.packages ?? []).Where(p => p.is_active && !string.IsNullOrWhiteSpace(p.name)).OrderBy(p => p.sort_order).ToList();
            var foodMenu = (profile?.food_menu ?? []).Where(f => !string.IsNullOrWhiteSpace(f.title) || !string.IsNullOrWhiteSpace(f.meal)).ToList();
            var nearbyPlaces = appointza.Services.OrganisationNearbyPlaceService.LegacyPlaces(profile);

            var cancellationPolicy = profile?.cancellation_policy ?? "";
            var paymentPolicy = profile?.payment_policy ?? "";
            var checkInTime = profile?.checkin_time ?? "14:00";
            var checkOutTime = profile?.checkout_time ?? "11:00";

            html = html.Replace("{{hospitality.cancellation_policy}}", cancellationPolicy);
            html = html.Replace("{{hospitality.payment_policy}}", paymentPolicy);
            html = html.Replace("{{hospitality.check_in_time}}", checkInTime);
            html = html.Replace("{{hospitality.check_out_time}}", checkOutTime);
            html = html.Replace("{{organisation.cancellation_policy}}", cancellationPolicy);
            html = html.Replace("{{organisation.payment_policy}}", paymentPolicy);
            html = html.Replace("{{organisation.check_in_time}}", checkInTime);
            html = html.Replace("{{organisation.check_out_time}}", checkOutTime);

            var hasPolicies = !string.IsNullOrWhiteSpace(cancellationPolicy)
                || !string.IsNullOrWhiteSpace(paymentPolicy)
                || !string.IsNullOrWhiteSpace(checkInTime)
                || !string.IsNullOrWhiteSpace(checkOutTime);
            // Default check-in/out times alone should not force an empty Policies section when
            // both policy texts are blank and there is no hospitality profile.
            if (profile == null && string.IsNullOrWhiteSpace(cancellationPolicy) && string.IsNullOrWhiteSpace(paymentPolicy))
            {
                hasPolicies = false;
            }
            html = ApplyConditionalSection(html, "{{#haspolicies}}", "{{/haspolicies}}", hasPolicies);

            html = ApplyConditionalSection(html, "{{#hasrooms}}", "{{/hasrooms}}", rooms.Count > 0);
            html = ApplyConditionalSection(html, "{{#haspackages}}", "{{/haspackages}}", packages.Count > 0);
            html = ApplyConditionalSection(html, "{{#hasfoodmenu}}", "{{/hasfoodmenu}}", foodMenu.Count > 0);
            html = ApplyConditionalSection(html, "{{#hasnearby}}", "{{/hasnearby}}", nearbyPlaces.Count > 0);

            html = ApplyLoopSection(html, "{{#rooms}}", "{{/rooms}}", rooms, (loop, room) =>
            {
                var code = ResolveRoomCode(room);
                var available = !string.Equals(room.status, "maintenance", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(room.status, "blocked", StringComparison.OrdinalIgnoreCase);
                var name = !string.IsNullOrWhiteSpace(room.room_name) ? room.room_name.Trim() : $"Room {room.room_number}";
                if (room == null) return "";
                var mainPhoto = RoomPhotoTemplate.FirstUrl(room, apiBaseUrl);
                var bookUrl = $"{frontendBaseUrl}/book?roomId={Uri.EscapeDataString(code)}&organisationId={organisationId}&locationId={locationId}";

                var roomHtml = RoomPhotoTemplate.PrepareLoop(loop, room, apiBaseUrl, mainPhoto)
                    .Replace("{{room.id}}", code)
                    .Replace("{{room.room_number}}", room.room_number ?? "")
                    .Replace("{{room.room_name}}", room.room_name ?? "")
                    .Replace("{{room.name}}", name)
                    .Replace("{{room.description}}", room.booking_rules?.description ?? "")
                    .Replace("{{room.type}}", room.room_type ?? "")
                    .Replace("{{room.capacity}}", (room.capacity?.total_guests ?? 2).ToString())
                    .Replace("{{room.price}}", ((IndiaClock.Today(DateTime.UtcNow).DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday) && (room.pricing?.weekend_price ?? 0) > 0 ? room.pricing!.weekend_price : (room.pricing?.price_per_night ?? 0)).ToString())
                    .Replace("{{room.weekday_price}}", (room.pricing?.price_per_night ?? 0).ToString())
                    .Replace("{{room.weekend_price}}", ((room.pricing?.weekend_price ?? 0) > 0 ? room.pricing!.weekend_price : (room.pricing?.price_per_night ?? 0)).ToString())
                    .Replace("{{room.main_photo}}", mainPhoto)
                    .Replace("{{room.video_url}}", room.booking_rules?.video_url ?? "")
                    // Public template never shows occupied/reserved — guests book via dates on /book.
                    .Replace("{{room.status}}", available ? "available" : room.status ?? "")
                    .Replace("{{room.status_label}}", available ? "Available" : FormatRoomStatusLabel(room.status))
                    .Replace("{{ROOM_BOOK_URL}}", bookUrl);

                // Always show Book on the public site when the room is not permanently blocked.
                roomHtml = ApplyConditionalSection(roomHtml, "{{#if_room_available}}", "{{/if_room_available}}", available);
                roomHtml = ApplyConditionalSection(roomHtml, "{{#if_room_unavailable}}", "{{/if_room_unavailable}}", !available);
                return roomHtml;
            });

            html = ApplyLoopSection(html, "{{#packages}}", "{{/packages}}", packages, (loop, pkg) =>
            {
                var packageId = !string.IsNullOrWhiteSpace(pkg.id) ? pkg.id.Trim() : $"name:{pkg.name.Trim().ToLowerInvariant()}";
                var bookUrl = $"{frontendBaseUrl}/book?packageId={Uri.EscapeDataString(packageId)}&organisationId={organisationId}&locationId={locationId}";
                var packagePrice = PublicSiteDisplay.FormatInrPrice(pkg.price);
                return loop
                    .Replace("₹{{package.price}}", packagePrice)
                    .Replace("₹ {{package.price}}", packagePrice)
                    .Replace("{{package.id}}", packageId)
                    .Replace("{{package.name}}", pkg.name ?? "")
                    .Replace("{{package.price}}", packagePrice)
                    .Replace("{{package.description}}", pkg.description ?? "")
                    .Replace("{{package.badge}}", pkg.badge ?? "")
                    .Replace("{{package.image_url}}", ResolveHospitalityMediaUrl(pkg.image_url, apiBaseUrl, ""))
                    .Replace("{{package.minimum_nights}}", pkg.minimum_nights.ToString())
                    .Replace("{{package.max_guests}}", pkg.max_guests.ToString())
                    .Replace("{{package.room_type}}", pkg.room_type ?? "")
                    .Replace("{{package.includes}}", string.Join(" · ", pkg.includes ?? []))
                    .Replace("{{PACKAGE_BOOK_URL}}", bookUrl);
            });

            html = ApplyLoopSection(html, "{{#food_menu}}", "{{/food_menu}}", foodMenu, (loop, item) =>
            {
                var foodImg = ResolveHospitalityMediaUrl(item.image_url, apiBaseUrl, "");
                var foodHtml = ApplyConditionalSection(loop, "{{#food_image}}", "{{/food_image}}", !string.IsNullOrEmpty(foodImg))
                    .Replace("{{food.meal}}", item.meal ?? "")
                    .Replace("{{food.title}}", item.title ?? "")
                    .Replace("{{food.description}}", item.description ?? "")
                    .Replace("{{food.cuisines}}", string.Join(", ", item.cuisines ?? []))
                    .Replace("{{food.image_url}}", foodImg);
                if (!string.IsNullOrEmpty(foodImg)
                    && loop.IndexOf("food.image_url", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    var imgMarkup = $"<div class=\"appointza-food-media\"><img src=\"{System.Net.WebUtility.HtmlEncode(foodImg)}\" alt=\"{System.Net.WebUtility.HtmlEncode(item.title ?? item.meal ?? "")}\" loading=\"lazy\" style=\"width:100%;height:140px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.65rem;\" onerror=\"var m=this.parentElement;if(m)m.style.display='none';else this.style.display='none';\" /></div>";
                    var injected = new Regex("<(article|div)(\\b[^>]*)>", RegexOptions.IgnoreCase).Replace(foodHtml, m => m.Value + imgMarkup, 1);
                    foodHtml = injected != foodHtml ? injected : imgMarkup + foodHtml;
                }
                return foodHtml;
            });

            html = ApplyLoopSection(html, "{{#nearby_places}}", "{{/nearby_places}}", nearbyPlaces, (loop, place) =>
            {
                var placeImgUrl = ResolveHospitalityMediaUrl(place.image_url, apiBaseUrl, "");
                var mapUrl = (place.map_url ?? "").Trim();
                var placeHtml = ApplyConditionalSection(loop, "{{#place_image}}", "{{/place_image}}", !string.IsNullOrEmpty(placeImgUrl))
                    .Replace("{{place.name}}", place.name ?? "")
                    .Replace("{{place.distance}}", PublicSiteDisplay.FormatDistance(place.distance))
                    .Replace("{{place.travel_time}}", PublicSiteDisplay.FormatTravelTime(place.travel_time))
                    .Replace("{{place.icon}}", place.icon ?? "")
                    .Replace("{{place.image_url}}", placeImgUrl)
                    .Replace("{{place.map_url}}", mapUrl)
                    .Replace("{{place.note}}", System.Net.WebUtility.HtmlEncode(place.note ?? ""))
                    .Replace("{{place.category}}", System.Net.WebUtility.HtmlEncode(PublicSiteDisplay.PublicCategory(place.category)));
                if (string.IsNullOrEmpty(placeImgUrl))
                {
                    placeHtml = Regex.Replace(placeHtml, @"<div\s+class=[""'][^""']*appointza-nearby-media[^""']*[""'][^>]*>[\s\S]*?</div>", "", RegexOptions.IgnoreCase);
                    placeHtml = Regex.Replace(placeHtml, @"<img\b[^>]*src=[""']\s*[""'][^>]*>", "", RegexOptions.IgnoreCase);
                }
                else if (loop.IndexOf("place.image_url", StringComparison.OrdinalIgnoreCase) < 0
                    && loop.IndexOf("place_image", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    var nearbyMedia = $"<div class=\"appointza-nearby-media\"><img src=\"{System.Net.WebUtility.HtmlEncode(placeImgUrl)}\" alt=\"{System.Net.WebUtility.HtmlEncode(place.name ?? "")}\" loading=\"lazy\" style=\"width:100%;height:140px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.65rem;\" onerror=\"var m=this.parentElement;if(m)m.style.display='none';else this.style.display='none';\" /></div>";
                    var napzCard = new Regex("^\\s*<article\\b[^>]*class\\s*=\\s*[\"'][^\"']*\\bnearby-card\\b[^\"']*[\"'][^>]*>\\s*(?:<span\\b[^>]*>[\\s\\S]*?</span>\\s*)?<div\\b[^>]*>", RegexOptions.IgnoreCase).Match(placeHtml);
                    var firstCard = napzCard.Success
                        ? napzCard
                        : new Regex("<(article|div)(\\b[^>]*)>", RegexOptions.IgnoreCase).Match(placeHtml);
                    placeHtml = firstCard.Success
                        ? placeHtml.Insert(firstCard.Index + firstCard.Length, nearbyMedia)
                        : nearbyMedia + placeHtml;
                }
                if (string.IsNullOrEmpty(mapUrl))
                {
                    placeHtml = Regex.Replace(placeHtml, @"<a\b[^>]*>\s*View map\s*</a>", "", RegexOptions.IgnoreCase);
                }
                return placeHtml;
            });

            var guestServices = (profile?.guest_services ?? []).Where(g => g.is_active && !string.IsNullOrWhiteSpace(g.name)).ToList();
            html = ApplyConditionalSection(html, "{{#hasguestservices}}", "{{/hasguestservices}}", guestServices.Count > 0);
            html = ApplyLoopSection(html, "{{#guest_services}}", "{{/guest_services}}", guestServices, (loop, svc) =>
            {
                var svcImageUrl = ResolveHospitalityMediaUrl(svc.image_url, apiBaseUrl, "");
                var formattedPrice = FormatGuestServicePrice(svc.price, out var isNumericPrice);
                var guestHtml = ApplyConditionalSection(loop, "{{#guest_image}}", "{{/guest_image}}", !string.IsNullOrEmpty(svcImageUrl));
                guestHtml = ApplyConditionalSection(guestHtml, "{{#guest.image_url}}", "{{/guest.image_url}}", !string.IsNullOrEmpty(svcImageUrl));

                if (!string.IsNullOrEmpty(svcImageUrl)
                    && loop.IndexOf("guest.image_url", StringComparison.OrdinalIgnoreCase) < 0
                    && loop.IndexOf("guest_service.image_url", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    var imgMarkup = $"<div class=\"appointza-guest-service-media\"><img src=\"{System.Net.WebUtility.HtmlEncode(svcImageUrl)}\" alt=\"{System.Net.WebUtility.HtmlEncode(svc.name ?? "")}\" loading=\"lazy\" style=\"width:100%;height:180px;object-fit:cover;display:block;border-radius:10px;margin-bottom:0.75rem;\" onerror=\"var m=this.parentElement;if(m)m.style.display='none';else this.style.display='none';\" /></div>";
                    var injected = new Regex("<(article|div)(\\b[^>]*)>", RegexOptions.IgnoreCase).Replace(guestHtml, m => m.Value + imgMarkup, 1);
                    guestHtml = injected != guestHtml ? injected : imgMarkup + guestHtml;
                }

                guestHtml = guestHtml
                    .Replace("₹{{guest.price}}", formattedPrice)
                    .Replace("₹ {{guest.price}}", formattedPrice)
                    .Replace("₹{{guest_service.price}}", formattedPrice)
                    .Replace("₹ {{guest_service.price}}", formattedPrice);

                guestHtml = guestHtml
                    .Replace("{{guest_service.name}}", svc.name ?? "")
                    .Replace("{{guest_service.description}}", svc.description ?? "")
                    .Replace("{{guest_service.price}}", formattedPrice)
                    .Replace("{{guest_service.category}}", PublicSiteDisplay.PublicCategory(svc.category))
                    .Replace("{{guest_service.icon}}", svc.icon ?? "")
                    .Replace("{{guest_service.image_url}}", svcImageUrl)
                    .Replace("{{guest.name}}", svc.name ?? "")
                    .Replace("{{guest.description}}", svc.description ?? "")
                    .Replace("{{guest.price}}", formattedPrice)
                    .Replace("{{guest.category}}", PublicSiteDisplay.PublicCategory(svc.category))
                    .Replace("{{guest.icon}}", svc.icon ?? "")
                    .Replace("{{guest.image_url}}", svcImageUrl);

                if (string.IsNullOrEmpty(svcImageUrl))
                {
                    guestHtml = Regex.Replace(guestHtml, @"<div\s+class=[""'][^""']*appointza-guest-service-media[^""']*[""'][^>]*>[\s\S]*?</div>", "", RegexOptions.IgnoreCase);
                    guestHtml = Regex.Replace(guestHtml, @"<img\b[^>]*src=[""']\s*[""'][^>]*>", "", RegexOptions.IgnoreCase);
                }
                return guestHtml;
            });

            var publicReviews = (siteDetail.public_reviews ?? [])
                .Where(r => r.isactive && r.rating > 0)
                .OrderByDescending(r => r.created_at)
                .Take(12)
                .ToList();
            html = ApplyConditionalSection(html, "{{#hasreviews}}", "{{/hasreviews}}", publicReviews.Count > 0);
            html = ApplyLoopSection(html, "{{#reviews}}", "{{/reviews}}", publicReviews, (loop, rev) =>
                loop
                    .Replace("{{review.rating}}", rev.rating.ToString())
                    .Replace("{{review.comment}}", rev.comment ?? "")
                    .Replace("{{review.author}}", "Verified Guest")
                    .Replace("{{review.date}}", rev.created_at.ToString("dd MMM yyyy")));

            html = StripEmptyDataSections(html);
            html = AppendNearbyPlacesFallback(html, nearbyPlaces, apiBaseUrl);
            html = AppendGuestServicesFallback(html, guestServices, apiBaseUrl);

            return html;
        }

        private static string AppendMissingOfferingSections(
            string html,
            Sitedetails siteDetail,
            IList<Event> events,
            long organisationId,
            long locationId,
            string frontendBaseUrl)
        {
            if (string.IsNullOrEmpty(html) || organisationId <= 0 || locationId <= 0)
                return html;

            var activeRooms = (siteDetail.hospitality_rooms ?? []).Where(r => r.isactive
                && !string.Equals(r.status, "maintenance", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(r.status, "blocked", StringComparison.OrdinalIgnoreCase)).ToList();
            var hasRoomLinks = html.Contains("/book?roomId=", StringComparison.OrdinalIgnoreCase)
                || html.Contains("data-appointza-rooms-fallback", StringComparison.OrdinalIgnoreCase);

            var activeEvents = (events ?? new List<Event>()).Where(e => e.id > 0).ToList();
            var hasEventLinks = html.Contains("/user/events/", StringComparison.OrdinalIgnoreCase)
                || html.Contains("data-appointza-events-fallback", StringComparison.OrdinalIgnoreCase);

            var extra = new System.Text.StringBuilder();
            if (activeRooms.Count > 0 && !hasRoomLinks)
            {
                extra.Append("<section id=\"rooms\" data-appointza-rooms-fallback=\"1\" style=\"padding:2.5rem 1rem;background:#ffffff;border-top:1px solid #eef1f5;\">");
                extra.Append("<div style=\"max-width:1100px;margin:0 auto;\">");
                extra.Append("<div style=\"display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:1rem;margin-bottom:1.25rem;\">");
                extra.Append("<h2 style=\"margin:0;font-size:1.5rem;\">Rooms &amp; Stays</h2>");
                var allStaysUrl = $"{frontendBaseUrl}/book?organisationId={organisationId}&locationId={locationId}";
                extra.Append($"<a href=\"{System.Net.WebUtility.HtmlEncode(allStaysUrl)}\" style=\"display:inline-block;background:#2a5af5;color:#fff;padding:0.55rem 1rem;border-radius:8px;text-decoration:none;font-weight:600;font-size:0.9rem;\">Book a Stay</a>");
                extra.Append("</div>");
                extra.Append("<div style=\"display:grid;gap:1rem;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));\">");
                foreach (var room in activeRooms.Take(12))
                {
                    var code = ResolveRoomCode(room);
                    var roomName = !string.IsNullOrWhiteSpace(room.room_name) ? room.room_name.Trim() : $"Room {room.room_number}";
                    var price = room.pricing?.price_per_night ?? 0;
                    var bookUrl = $"{frontendBaseUrl}/book?roomId={Uri.EscapeDataString(code)}&organisationId={organisationId}&locationId={locationId}";
                    extra.Append("<article style=\"background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:1rem;display:flex;flex-direction:column;justify-content:space-between;gap:0.75rem;\">");
                    extra.Append("<div>");
                    extra.Append($"<div style=\"font-weight:600;font-size:1rem;\">{System.Net.WebUtility.HtmlEncode(roomName)}</div>");
                    if (price > 0)
                        extra.Append($"<div style=\"color:#475569;font-size:0.9rem;margin-top:0.25rem;\">₹{price:N0} / night</div>");
                    extra.Append("</div>");
                    extra.Append($"<a href=\"{System.Net.WebUtility.HtmlEncode(bookUrl)}\" style=\"display:inline-block;text-align:center;background:#2a5af5;color:#fff;padding:0.5rem 0.9rem;border-radius:8px;text-decoration:none;font-weight:600;font-size:0.85rem;\">Book Room</a>");
                    extra.Append("</article>");
                }
                extra.Append("</div></div></section>");
            }

            if (activeEvents.Count > 0 && !hasEventLinks)
            {
                extra.Append("<section id=\"events\" data-appointza-events-fallback=\"1\" style=\"padding:2.5rem 1rem;background:#f8fafc;border-top:1px solid #eef1f5;\">");
                extra.Append("<div style=\"max-width:1100px;margin:0 auto;\">");
                extra.Append("<h2 style=\"margin:0 0 1.25rem;font-size:1.5rem;\">Upcoming Events</h2>");
                extra.Append("<div style=\"display:grid;gap:1rem;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));\">");
                foreach (var evt in activeEvents.Take(12))
                {
                    var bookUrl = $"{frontendBaseUrl}/user/events/{evt.id}/book";
                    var dateLabel = FormatEventDateLabel(evt);
                    var amountLabel = evt.entry_amount <= 0 ? "Free" : $"₹{evt.entry_amount:0.##}";
                    extra.Append("<article style=\"background:#fff;border:1px solid #e2e8f0;border-radius:12px;padding:1rem;display:flex;flex-direction:column;justify-content:space-between;gap:0.75rem;\">");
                    extra.Append("<div>");
                    extra.Append($"<div style=\"font-weight:600;font-size:1rem;\">{System.Net.WebUtility.HtmlEncode(evt.event_name ?? "Event")}</div>");
                    if (!string.IsNullOrWhiteSpace(dateLabel))
                        extra.Append($"<div style=\"color:#475569;font-size:0.85rem;margin-top:0.25rem;\">{System.Net.WebUtility.HtmlEncode(dateLabel)}</div>");
                    extra.Append($"<div style=\"color:#0f172a;font-weight:600;font-size:0.9rem;margin-top:0.25rem;\">{System.Net.WebUtility.HtmlEncode(amountLabel)}</div>");
                    extra.Append("</div>");
                    extra.Append($"<a href=\"{System.Net.WebUtility.HtmlEncode(bookUrl)}\" style=\"display:inline-block;text-align:center;background:#2a5af5;color:#fff;padding:0.5rem 0.9rem;border-radius:8px;text-decoration:none;font-weight:600;font-size:0.85rem;\">Book Event</a>");
                    extra.Append("</article>");
                }
                extra.Append("</div></div></section>");
            }

            if (extra.Length == 0)
                return html;

            var nearbyIdx = html.IndexOf("id=\"nearby\"", StringComparison.OrdinalIgnoreCase);
            if (nearbyIdx >= 0)
            {
                var sectionStart = html.LastIndexOf("<section", nearbyIdx, StringComparison.OrdinalIgnoreCase);
                if (sectionStart >= 0)
                    return html[..sectionStart] + extra + html[sectionStart..];
            }
            var footer = html.LastIndexOf("<footer", StringComparison.OrdinalIgnoreCase);
            if (footer >= 0)
                return html[..footer] + extra + html[footer..];
            var body = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (body >= 0)
                return html[..body] + extra + html[body..];
            return html + extra;
        }

        private const string EmptyLoopSentinel = "<!--az-empty-loop-->";

        private static string StripEmptyDataSections(string html)
        {
            if (string.IsNullOrEmpty(html) || !html.Contains(EmptyLoopSentinel, StringComparison.Ordinal))
                return html;

            html = Regex.Replace(
                html,
                @"<section\b[^>]*>(?:(?!</?section\b)[\s\S])*?" + Regex.Escape(EmptyLoopSentinel) + @"(?:(?!</?section\b)[\s\S])*?</section>",
                m =>
                {
                    var block = m.Value;
                    if (Regex.IsMatch(block, @"<(?:form|iframe|article)\b|/book\?|/book-appointment/|/user/events/", RegexOptions.IgnoreCase))
                        return block.Replace(EmptyLoopSentinel, "");
                    return "";
                },
                RegexOptions.IgnoreCase);

            return html.Replace(EmptyLoopSentinel, "");
        }

        private static string ResolveRoomCode(OrganisationRoom room)
        {
            var code = room.booking_rules?.room_code?.Trim();
            if (!string.IsNullOrEmpty(code))
                return code;
            if (!string.IsNullOrWhiteSpace(room.room_number))
                return $"room-{room.room_number.Trim().Replace(' ', '-').ToLowerInvariant()}";
            return $"room-{room.id}";
        }

        private static string ResolveHospitalityMediaUrl(string value, string apiBaseUrl, string fallback)
        {
            var trimmed = (value ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
                return fallback;
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return trimmed;
            if (trimmed.StartsWith("/", StringComparison.Ordinal))
                return $"{apiBaseUrl}{trimmed}";
            if (long.TryParse(trimmed, out var id) && id > 0)
                return $"{apiBaseUrl}/api/Files/Get?id={id}";
            return trimmed;
        }

        internal static string FormatServiceDuration(long minutes)
        {
            if (minutes <= 0) return "";
            if (minutes < 60) return $"{minutes} min";
            var hrs = minutes / 60;
            var rem = minutes % 60;
            return rem == 0 ? $"{hrs} hr" : $"{hrs} hr {rem} min";
        }

        internal static string ResolveEventStartTime(Event evt)
        {
            var direct = (evt.start_time ?? "").Trim();
            if (!string.IsNullOrEmpty(direct)) return direct;
            return (evt.timing_config?.StartTime ?? "").Trim();
        }

        internal static string ResolveEventEndTime(Event evt)
        {
            var direct = (evt.end_time ?? "").Trim();
            if (!string.IsNullOrEmpty(direct)) return direct;
            return (evt.timing_config?.EndTime ?? "").Trim();
        }

        internal static string FormatTime12h(string? raw)
        {
            var value = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(value)) return "";
            if (TimeSpan.TryParse(value, out var ts))
            {
                var dt = DateTime.Today.Add(ts);
                return dt.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
            }
            return value;
        }

        internal static string FormatEventTimeRange(Event evt)
        {
            var start = FormatTime12h(ResolveEventStartTime(evt));
            var end = FormatTime12h(ResolveEventEndTime(evt));
            if (!string.IsNullOrEmpty(start) && !string.IsNullOrEmpty(end))
                return $"{start} – {end}";
            return !string.IsNullOrEmpty(start) ? start : end;
        }

        internal static string FormatEventDateLabel(Event evt)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (string.Equals(evt.event_type, "range", StringComparison.OrdinalIgnoreCase) && evt.from_date.HasValue && evt.to_date.HasValue)
                return $"{evt.from_date.Value.ToString("dd MMM yyyy", ci)} – {evt.to_date.Value.ToString("dd MMM yyyy", ci)}";
            if (evt.event_date.HasValue)
                return evt.event_date.Value.ToString("dd MMM yyyy", ci);
            if (evt.from_date.HasValue && evt.to_date.HasValue)
                return $"{evt.from_date.Value.ToString("dd MMM yyyy", ci)} – {evt.to_date.Value.ToString("dd MMM yyyy", ci)}";
            if (evt.from_date.HasValue)
                return evt.from_date.Value.ToString("dd MMM yyyy", ci);
            return "";
        }

        internal static string FormatEventSchedule(string dateLabel, string timeLabel)
        {
            if (!string.IsNullOrEmpty(dateLabel) && !string.IsNullOrEmpty(timeLabel))
                return $"{dateLabel} · {timeLabel}";
            return !string.IsNullOrEmpty(dateLabel) ? dateLabel : timeLabel;
        }

        private static string FormatRoomStatusLabel(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
                return "Unknown";
            return char.ToUpper(status[0]) + status[1..].Replace('_', ' ');
        }

        private static string ApplyConditionalSection(string template, string startMarker, string endMarker, bool keepContent)
        {
            var startIdx = template.IndexOf(startMarker, StringComparison.Ordinal);
            var endIdx = template.IndexOf(endMarker, StringComparison.Ordinal);
            if (startIdx < 0 || endIdx <= startIdx)
            {
                return template.Replace(startMarker, "").Replace(endMarker, "");
            }

            if (keepContent)
            {
                var content = template.Substring(startIdx + startMarker.Length, endIdx - startIdx - startMarker.Length);
                return template.Substring(0, startIdx) + content + template.Substring(endIdx + endMarker.Length);
            }

            return template.Substring(0, startIdx) + template.Substring(endIdx + endMarker.Length);
        }

        private static string RemoveSection(string template, string startMarker, string endMarker)
        {
            var startIdx = template.IndexOf(startMarker, StringComparison.Ordinal);
            var endIdx = template.IndexOf(endMarker, StringComparison.Ordinal);
            if (startIdx < 0 || endIdx <= startIdx)
            {
                return template.Replace(startMarker, "").Replace(endMarker, "");
            }

            return template.Substring(0, startIdx) + template.Substring(endIdx + endMarker.Length);
        }

        private static string ApplyLoopSection<T>(
            string template,
            string startMarker,
            string endMarker,
            IList<T> items,
            Func<string, T, string> renderItem)
        {
            var startIdx = template.IndexOf(startMarker, StringComparison.Ordinal);
            var endIdx = template.IndexOf(endMarker, StringComparison.Ordinal);
            if (startIdx < 0 || endIdx <= startIdx)
            {
                return template.Replace(startMarker, "").Replace(endMarker, "");
            }

            if (items == null || items.Count == 0)
            {
                return template.Substring(0, startIdx) + EmptyLoopSentinel + template.Substring(endIdx + endMarker.Length);
            }

            var loopTemplate = template.Substring(startIdx + startMarker.Length, endIdx - startIdx - startMarker.Length);
            var content = string.Join("", items.Select(item => renderItem(loopTemplate, item)));
            return template.Substring(0, startIdx) + content + template.Substring(endIdx + endMarker.Length);
        }

        private static string BuildVideoEmbedUrl(string raw)
        {
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return "";
            }

            var host = uri.Host.ToLowerInvariant();
            if (host.StartsWith("www."))
            {
                host = host.Substring(4);
            }

            if (host == "youtu.be")
            {
                var id = uri.AbsolutePath.Trim('/').Split('/').FirstOrDefault() ?? "";
                return Regex.IsMatch(id, @"^[\w-]{6,}$")
                    ? $"https://www.youtube-nocookie.com/embed/{id}"
                    : "";
            }

            if (host == "youtube.com" || host == "m.youtube.com")
            {
                var path = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
                var id = query.TryGetValue("v", out var value)
                    ? value.FirstOrDefault() ?? ""
                    : path.Length > 1 && new[] { "embed", "shorts", "live" }.Contains(path[0])
                        ? path[1]
                        : "";
                return Regex.IsMatch(id, @"^[\w-]{6,}$")
                    ? $"https://www.youtube-nocookie.com/embed/{id}"
                    : "";
            }

            if (host == "vimeo.com" || host == "player.vimeo.com")
            {
                var id = uri.AbsolutePath
                    .Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(part => part.All(char.IsDigit)) ?? "";
                return id.Length > 0 ? $"https://player.vimeo.com/video/{id}" : "";
            }

            return uri.AbsoluteUri;
        }
    }
} 