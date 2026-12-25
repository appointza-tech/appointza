using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appointza.ApiControllers
{
    /// <summary>
    /// Salespilot Phase 1 social accounts, composer, calendar, and OAuth.
    /// Organisation id always comes from the authenticated owner/staff context.
    /// </summary>
    [ApiController]
    [Route("api/social")]
    [Authenticate]
    public class SocialController : ControllerBase
    {
        private readonly SocialAccountService _accounts;
        private readonly SocialPostService _posts;

        public SocialController(SocialAccountService accounts, SocialPostService posts)
        {
            _accounts = accounts;
            _posts = posts;
        }

        [HttpGet("limits")]
        public ActionResult<ActionRes<List<SocialCaptionLimitDto>>> Limits()
        {
            try
            {
                SocialAccess.Require(HttpContext.Items["usercontext"] as UsersContext, SocialAction.View);
                var item = SocialNetworks.Phase1.Select(SocialCaptionRules.LimitFor).ToList();
                return Ok(new ActionRes<List<SocialCaptionLimitDto>> { item = item });
            }
            catch (Exception ex)
            {
                return MapError(ex);
            }
        }

        [HttpGet("accounts")]
        public async Task<ActionResult<ActionRes<List<SocialAccountDto>>>> ListAccounts()
        {
            try { return Ok(new ActionRes<List<SocialAccountDto>> { item = await _accounts.ListAsync() }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("accounts/oauth/start")]
        public async Task<ActionResult<ActionRes<SocialOAuthStartRes>>> StartOAuth([FromBody] SocialOAuthStartReq? body)
        {
            try { return Ok(new ActionRes<SocialOAuthStartRes> { item = await _accounts.StartOAuthAsync(body ?? new SocialOAuthStartReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("oauth/callback")]
        [AllowAnonymous]
        public async Task<IActionResult> OAuthCallback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error)
        {
            var ui = "/organization/social/accounts";
            try
            {
                if (!string.IsNullOrWhiteSpace(error))
                    return Redirect($"{ui}?oauth=error&message={Uri.EscapeDataString(error)}");
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
                    return Redirect($"{ui}?oauth=error&message=missing_code");
                await _accounts.CompleteOAuthAsync(code, state);
                return Redirect($"{ui}?oauth=connected");
            }
            catch (Exception ex)
            {
                return Redirect($"{ui}?oauth=error&message={Uri.EscapeDataString(ex.Message)}");
            }
        }

        [HttpPost("accounts/bluesky/connect")]
        public async Task<ActionResult<ActionRes<SocialAccountDto>>> ConnectBluesky([FromBody] SocialBlueskyConnectReq? body)
        {
            try { return Ok(new ActionRes<SocialAccountDto> { item = await _accounts.ConnectBlueskyAsync(body ?? new SocialBlueskyConnectReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("accounts/sandbox-connect")]
        public async Task<ActionResult<ActionRes<SocialAccountDto>>> SandboxConnect([FromBody] SocialSandboxConnectReq? body)
        {
            try { return Ok(new ActionRes<SocialAccountDto> { item = await _accounts.SandboxConnectAsync(body ?? new SocialSandboxConnectReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("accounts/{id:guid}/disconnect")]
        public async Task<ActionResult<ActionRes<bool>>> Disconnect(Guid id)
        {
            try
            {
                await _accounts.DisconnectAsync(id);
                return Ok(new ActionRes<bool> { item = true });
            }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("accounts/{id:guid}/toggle")]
        public async Task<ActionResult<ActionRes<SocialAccountDto>>> Toggle(Guid id, [FromBody] SocialAccountToggleReq? body)
        {
            try { return Ok(new ActionRes<SocialAccountDto> { item = await _accounts.ToggleAsync(id, body?.enabled ?? true) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("accounts/{id:guid}/health")]
        public async Task<ActionResult<ActionRes<SocialAccountDto>>> Health(Guid id)
        {
            try { return Ok(new ActionRes<SocialAccountDto> { item = await _accounts.HealthCheckAsync(id) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("booking-links")]
        public async Task<ActionResult<ActionRes<SocialBookingLinksDto>>> BookingLinks()
        {
            try { return Ok(new ActionRes<SocialBookingLinksDto> { item = await _accounts.BookingLinksAsync() }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("posts")]
        public async Task<ActionResult<ActionRes<List<SocialPostDto>>>> ListPosts([FromQuery] string? status = null)
        {
            try { return Ok(new ActionRes<List<SocialPostDto>> { item = await _posts.ListAsync(status) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("posts/{id:guid}")]
        public async Task<ActionResult<ActionRes<SocialPostDto>>> GetPost(Guid id)
        {
            try { return Ok(new ActionRes<SocialPostDto> { item = await _posts.GetAsync(id) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("posts")]
        public async Task<ActionResult<ActionRes<SocialPostDto>>> CreatePost([FromBody] SocialPostUpsertReq? body)
        {
            try { return Ok(new ActionRes<SocialPostDto> { item = await _posts.CreateAsync(body ?? new SocialPostUpsertReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPut("posts/{id:guid}")]
        public async Task<ActionResult<ActionRes<SocialPostDto>>> UpdatePost(Guid id, [FromBody] SocialPostUpsertReq? body)
        {
            try { return Ok(new ActionRes<SocialPostDto> { item = await _posts.UpdateAsync(id, body ?? new SocialPostUpsertReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpDelete("posts/{id:guid}")]
        public async Task<ActionResult<ActionRes<bool>>> DeletePost(Guid id)
        {
            try
            {
                await _posts.DeleteAsync(id);
                return Ok(new ActionRes<bool> { item = true });
            }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("calendar")]
        public async Task<ActionResult<ActionRes<List<SocialPostDto>>>> Calendar(
            [FromQuery] DateTime? from_utc,
            [FromQuery] DateTime? to_utc,
            [FromQuery] string? status,
            [FromQuery] string? network)
        {
            try
            {
                var item = await _posts.CalendarAsync(new SocialCalendarQuery
                {
                    from_utc = from_utc ?? DateTime.UtcNow.Date.AddDays(-7),
                    to_utc = to_utc ?? DateTime.UtcNow.Date.AddDays(38),
                    status = status,
                    network = network,
                });
                return Ok(new ActionRes<List<SocialPostDto>> { item = item });
            }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("posts/{id:guid}/reschedule")]
        public async Task<ActionResult<ActionRes<SocialPostDto>>> Reschedule(Guid id, [FromBody] SocialRescheduleReq? body)
        {
            try { return Ok(new ActionRes<SocialPostDto> { item = await _posts.RescheduleAsync(id, body ?? new SocialRescheduleReq()) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("posts/{id:guid}/retry")]
        public async Task<ActionResult<ActionRes<SocialPostDto>>> Retry(Guid id)
        {
            try { return Ok(new ActionRes<SocialPostDto> { item = await _posts.RetryFailedAsync(id) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpGet("posts/{id:guid}/attempts")]
        public async Task<ActionResult<ActionRes<List<SocialPublishAttemptDto>>>> Attempts(Guid id)
        {
            try { return Ok(new ActionRes<List<SocialPublishAttemptDto>> { item = await _posts.AttemptsAsync(id) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("media")]
        [RequestSizeLimit(52_428_800)]
        public async Task<ActionResult<ActionRes<SocialMediaAssetDto>>> UploadMedia([FromForm] IFormFile file, [FromForm] string? alt_text)
        {
            try { return Ok(new ActionRes<SocialMediaAssetDto> { item = await _posts.UploadMediaAsync(file, alt_text) }); }
            catch (Exception ex) { return MapError(ex); }
        }

        [HttpPost("media/{id:guid}/alt")]
        public async Task<ActionResult<ActionRes<bool>>> UpdateAlt(Guid id, [FromBody] Dictionary<string, string>? body)
        {
            try
            {
                await _posts.UpdateMediaAltAsync(id, body != null && body.TryGetValue("alt_text", out var alt) ? alt : "");
                return Ok(new ActionRes<bool> { item = true });
            }
            catch (Exception ex) { return MapError(ex); }
        }

        private ActionResult MapError(Exception ex)
        {
            if (ex is UnauthorizedAccessException)
            {
                var ctx = HttpContext.Items["usercontext"] as UsersContext;
                if (ctx == null || ctx.userid <= 0)
                    return Unauthorized(new { message = "Unauthorized" });
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
        }
    }
}
