using appointza.AI.Context;
using appointza.AI.Models;
using appointza.AI.Navigation;
using appointza.AI.Orchestration;
using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;

namespace appointza.ApiControllers
{
    [ApiController]
    [Route("api/assistant")]
    [Authenticate]
    public sealed class AssistantController : ControllerBase
    {
        private readonly AssistantOrchestrator _orchestrator;
        private readonly ConversationContextService _conversations;
        private readonly RequestState _requestState;
        private readonly ILogger<AssistantController> _logger;

        public AssistantController(
            AssistantOrchestrator orchestrator,
            ConversationContextService conversations,
            RequestState requestState,
            ILogger<AssistantController> logger)
        {
            _orchestrator = orchestrator;
            _conversations = conversations;
            _requestState = requestState;
            _logger = logger;
        }

        [HttpGet("status")]
        public ActionResult<AssistantStatusResponse> Status()
        {
            return Ok(_orchestrator.GetStatus());
        }

        [HttpGet("screens")]
        public ActionResult<List<AssistantScreenDto>> Screens()
        {
            return Ok(NavigationRegistry.ToDtos());
        }

        [HttpPost("chat")]
        public async Task<ActionResult<AssistantChatResponse>> Chat(
            [FromBody] AssistantChatRequest? request,
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                if (request == null || string.IsNullOrWhiteSpace(request.message))
                    return BadRequest(new { message = "Message is required." });

                var ctx = BuildUserContext(user, request.context);
                var result = await _orchestrator.ChatAsync(request, ctx, cancellationToken);
                return Ok(result);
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
                _logger.LogError(ex, "Assistant chat failed");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "Sorry, I could not process your request."
                });
            }
        }

        [HttpPost("actions/confirm")]
        public async Task<ActionResult<AssistantChatResponse>> Confirm(
            [FromBody] AssistantConfirmRequest? request,
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                if (request == null || string.IsNullOrWhiteSpace(request.confirmToken))
                    return BadRequest(new { message = "Confirmation token is required." });

                var ctx = BuildUserContext(user, null);
                var result = await _orchestrator.ConfirmAsync(request, ctx, cancellationToken);
                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Assistant confirm failed");
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "Sorry, I could not confirm that action."
                });
            }
        }

        [HttpGet("conversations")]
        public async Task<ActionResult<List<AssistantConversationSummary>>> Conversations(
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                var items = await _conversations.ListAsync(
                    user.organisationid, user.userid, cancellationToken);
                return Ok(items);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
        }

        [HttpGet("conversations/{id:guid}")]
        public async Task<ActionResult<AssistantConversationDetail>> Conversation(
            Guid id,
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                var detail = await _conversations.GetAsync(
                    id, user.organisationid, user.userid, cancellationToken);
                if (detail == null) return NotFound(new { message = "Conversation not found." });
                return Ok(detail);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
        }

        [HttpDelete("conversations/{id:guid}")]
        public async Task<ActionResult> DeleteConversation(
            Guid id,
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                await _conversations.DeleteAsync(
                    id, user.organisationid, user.userid, cancellationToken);
                return Ok(new { success = true });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
        }

        [HttpPost("feedback")]
        public async Task<ActionResult> Feedback(
            [FromBody] AssistantFeedbackRequest? request,
            CancellationToken cancellationToken)
        {
            try
            {
                var user = RequireOrgUser();
                if (request == null || request.rating < 1 || request.rating > 5)
                    return BadRequest(new { message = "Valid rating (1-5) is required." });

                await _conversations.SaveFeedbackAsync(request, user.userid, cancellationToken);
                return Ok(new { success = true });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ApiErrorResponse.Client(ApiErrorResponse.MessageOrSafe(ex, "Access denied."), HttpContext));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        private UsersContext RequireOrgUser()
        {
            var user = _requestState.usercontext;
            if (user == null || user.userid <= 0)
                throw new UnauthorizedAccessException("Unauthorized");
            if (user.organisationid <= 0)
                throw new UnauthorizedAccessException("Organisation context required.");
            return user;
        }

        private static AssistantUserContext BuildUserContext(
            UsersContext user,
            AssistantClientContext? context)
        {
            return new AssistantUserContext
            {
                UserId = user.userid,
                OrganisationId = user.organisationid,
                OrganisationLocationId = user.organisationlocationid,
                Language = context?.language ?? "en",
                ScreenId = context?.screenId ?? "unknown"
            };
        }
    }
}
