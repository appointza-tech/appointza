using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using Microsoft.AspNetCore.Mvc;
using appointza.Utils;

namespace appointza.ApiControllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authenticate]
    public class OrganisationCommunicationIntegrationController : ControllerBase
    {
        private readonly OrganisationCommunicationIntegrationService _service;

        public OrganisationCommunicationIntegrationController(OrganisationCommunicationIntegrationService service)
        {
            _service = service;
        }

        /// <summary>
        /// List WhatsApp/email integrations for an organisation (no raw secrets).
        /// </summary>
        [HttpPost("Select")]
        public async Task<ActionResult<ActionRes<List<OrganisationIntegrationSafe>>>> Select(ActionReq<OrganisationIntegrationSelectReq> req)
        {
            try
            {
                var result = new ActionRes<List<OrganisationIntegrationSafe>>();
                result.item = await _service.Select(req.item ?? new OrganisationIntegrationSelectReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
        }

        /// <summary>
        /// Create or update WhatsApp Business connection. Access token is encrypted server-side.
        /// </summary>
        [HttpPost("UpsertWhatsApp")]
        public async Task<ActionResult<ActionRes<OrganisationIntegrationSafe>>> UpsertWhatsApp(ActionReq<WhatsAppIntegrationUpsertReq> req)
        {
            var result = new ActionRes<OrganisationIntegrationSafe>();
            try
            {
                result.item = await _service.UpsertWhatsApp(req.item ?? new WhatsAppIntegrationUpsertReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        /// <summary>
        /// Create or update email connection. Tokens/passwords encrypted server-side; never returned.
        /// </summary>
        [HttpPost("UpsertEmail")]
        public async Task<ActionResult<ActionRes<OrganisationIntegrationSafe>>> UpsertEmail(ActionReq<EmailIntegrationUpsertReq> req)
        {
            var result = new ActionRes<OrganisationIntegrationSafe>();
            try
            {
                result.item = await _service.UpsertEmail(req.item ?? new EmailIntegrationUpsertReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        /// <summary>
        /// Re-subscribe WABA apps and force the phone-number webhook override to Appointza.
        /// Fixes the common case where Meta Test works but real chats hit a stale ngrok URL.
        /// </summary>
        [HttpPost("SyncInboundWebhook")]
        public async Task<ActionResult<ActionRes<OrganisationIntegrationSafe>>> SyncInboundWebhook(
            ActionReq<OrganisationIntegrationDisconnectReq> req)
        {
            var result = new ActionRes<OrganisationIntegrationSafe>();
            try
            {
                result.item = await _service.SyncInboundWebhook(
                    req.item ?? new OrganisationIntegrationDisconnectReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("Disconnect")]
        public async Task<ActionResult<ActionRes<bool>>> Disconnect(ActionReq<OrganisationIntegrationDisconnectReq> req)
        {
            var result = new ActionRes<bool>();
            try
            {
                result.item = await _service.Disconnect(req.item ?? new OrganisationIntegrationDisconnectReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("Delete")]
        public async Task<ActionResult<ActionRes<bool>>> Delete(ActionReq<OrganisationIntegrationDisconnectReq> req)
        {
            var result = new ActionRes<bool>();
            try
            {
                result.item = await _service.Delete(req.item ?? new OrganisationIntegrationDisconnectReq());
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.FromCaught(ex, "Access denied.", HttpContext));
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }
    }
}
