using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;

namespace appointza.ApiControllers
{
    [ApiController]
    [Route("api/crm/email/campaigns")]
    [Authenticate]
    public class EmailCampaignController : ControllerBase
    {
        private readonly EmailCampaignService _campaigns;
        private readonly OrganisationEmailMailService _mail;
        private readonly ILogger<EmailCampaignController> _logger;

        public EmailCampaignController(
            EmailCampaignService campaigns,
            OrganisationEmailMailService mail,
            ILogger<EmailCampaignController> logger)
        {
            _campaigns = campaigns;
            _mail = mail;
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<ActionRes<List<EmailCampaignDto>>>> List(
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            [FromQuery] int limit = 50,
            [FromQuery] int offset = 0)
        {
            try
            {
                var item = await _campaigns.Select(new EmailCampaignSelectReq
                {
                    search = search ?? "",
                    status = status ?? "",
                    limit = limit,
                    offset = offset,
                });
                return Ok(new ActionRes<List<EmailCampaignDto>> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email campaign list failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load email campaigns.", HttpContext));
            }
        }

        [HttpGet("{id:long}")]
        public async Task<ActionResult<ActionRes<EmailCampaignDto>>> Get(long id)
        {
            try
            {
                var item = await _campaigns.GetById(id);
                if (item == null) return NotFound(new { success = false, message = "Campaign not found." });
                return Ok(new ActionRes<EmailCampaignDto> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email campaign get failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load campaign.", HttpContext));
            }
        }

        [HttpGet("{id:long}/recipients")]
        public async Task<ActionResult<ActionRes<List<EmailCampaignRecipientDto>>>> Recipients(long id)
        {
            try
            {
                var item = await _campaigns.ListRecipients(id);
                return Ok(new ActionRes<List<EmailCampaignRecipientDto>> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email campaign recipients failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load recipients.", HttpContext));
            }
        }

        [HttpPost]
        public async Task<ActionResult<ActionRes<EmailCampaignDto>>> Create([FromBody] EmailCampaignUpsertReq? body)
        {
            try
            {
                var item = await _campaigns.Create(body ?? new EmailCampaignUpsertReq());
                return Ok(new ActionRes<EmailCampaignDto> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email campaign create failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not create campaign.", HttpContext));
            }
        }

        [HttpPost("{id:long}/send")]
        public async Task<ActionResult<ActionRes<EmailSendResult>>> Send(long id)
        {
            try
            {
                var item = await _campaigns.SendNow(id);
                return Ok(new ActionRes<EmailSendResult> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email campaign send failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not send campaign.", HttpContext));
            }
        }

        [HttpPost("test-send")]
        public async Task<ActionResult<ActionRes<EmailSendResult>>> TestSend([FromBody] EmailTestSendReq? body)
        {
            try
            {
                var item = await _campaigns.TestSend(body ?? new EmailTestSendReq());
                return Ok(new ActionRes<EmailSendResult> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email test send failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Test send failed.", HttpContext));
            }
        }

        [HttpPost("inbox/sync")]
        public async Task<ActionResult<ActionRes<EmailInboxSyncResult>>> SyncInbox([FromQuery] int limit = 40)
        {
            try
            {
                var item = await _mail.SyncInbox(limit);
                return Ok(new ActionRes<EmailInboxSyncResult> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email inbox sync failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Inbox sync failed.", HttpContext));
            }
        }

        [HttpGet("connection-status")]
        public async Task<ActionResult<ActionRes<EmailConnectionStatusDto>>> ConnectionStatus(
            [FromServices] appointza.Services.OrganisationEmailMailService mail)
        {
            try
            {
                var item = await mail.GetConnectionStatusAsync();
                return Ok(new ActionRes<EmailConnectionStatusDto> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email connection status failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load email connection status.", HttpContext));
            }
        }

        [HttpPost("verify-connection")]
        public async Task<ActionResult<ActionRes<EmailVerifyConnectionResult>>> VerifyConnection(
            [FromServices] appointza.Services.OrganisationEmailMailService mail)
        {
            try
            {
                var item = await mail.VerifyConnectionAsync();
                return Ok(new ActionRes<EmailVerifyConnectionResult> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email verify connection failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Email verification failed.", HttpContext));
            }
        }

        [HttpPost("inbox/reply")]
        public async Task<ActionResult<ActionRes<EmailMessageDto>>> Reply(
            [FromBody] EmailReplyReq? body,
            [FromServices] appointza.Services.OrganisationEmailMailService mail)
        {
            try
            {
                var item = await mail.ReplyAsync(body ?? new EmailReplyReq());
                return Ok(new ActionRes<EmailMessageDto> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email reply failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not send reply.", HttpContext));
            }
        }

        [HttpGet("inbox")]
        public async Task<ActionResult<ActionRes<List<EmailMessageDto>>>> Inbox([FromQuery] int limit = 50)
        {
            try
            {
                var item = await _mail.ListMessages(limit);
                return Ok(new ActionRes<List<EmailMessageDto>> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email inbox list failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load inbox.", HttpContext));
            }
        }

        /// <summary>
        /// Email log: recent outbound messages for the org (to, subject, status, created_at).
        /// </summary>
        [HttpGet("outbound")]
        public async Task<ActionResult<ActionRes<List<EmailMessageDto>>>> OutboundLog([FromQuery] int limit = 50)
        {
            try
            {
                var item = await _mail.ListOutboundMessages(limit);
                return Ok(new ActionRes<List<EmailMessageDto>> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email outbound log failed");
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not load email log.", HttpContext));
            }
        }

        /// <summary>
        /// Retry: re-send an outbound log entry for this organisation and record a new attempt.
        /// </summary>
        [HttpPost("outbound/{id:long}/retry")]
        public async Task<ActionResult<ActionRes<EmailSendResult>>> RetryOutbound(long id)
        {
            try
            {
                var item = await _mail.RetryOutboundAsync(id);
                return Ok(new ActionRes<EmailSendResult> { item = item });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email outbound retry failed for {Id}", id);
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Could not retry email.", HttpContext));
            }
        }
    }
}
