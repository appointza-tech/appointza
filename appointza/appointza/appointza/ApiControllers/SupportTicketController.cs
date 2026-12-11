using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;

namespace appointza.Controllers
{
    /// <summary>
    /// Org users raise support tickets from the in-app assistant chat.
    /// Super-admin list/resolve lives on SuperAdminController.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authenticate]
    public class SupportTicketController : ControllerBase
    {
        private readonly SupportTicketService supportTicketService;
        private readonly RequestState requestState;
        private readonly ILogger<SupportTicketController> logger;

        public SupportTicketController(
            SupportTicketService supportTicketService,
            RequestState requestState,
            ILogger<SupportTicketController> logger)
        {
            this.supportTicketService = supportTicketService;
            this.requestState = requestState;
            this.logger = logger;
        }

        [HttpPost("Create")]
        public async Task<ActionResult<ActionRes<SupportTicket>>> Create(ActionReq<SupportTicketCreateReq> req)
        {
            try
            {
                var user = requestState.usercontext;
                if (user == null || user.userid <= 0)
                    return Unauthorized(new { message = "Unauthorized" });
                if (user.organisationid <= 0)
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Organisation context required." });

                var created = await supportTicketService.Create(
                    req?.item ?? new SupportTicketCreateReq(),
                    user.organisationid,
                    user.userid);

                return Ok(new ActionRes<SupportTicket> { item = created });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Support ticket create failed");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "Could not create the support ticket. Please try again."
                });
            }
        }
    }
}
