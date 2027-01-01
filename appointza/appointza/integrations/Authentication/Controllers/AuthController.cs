using appointza.Models;
using appointza.Authentication.Services;
using appointza.Authentication.Models;
using appointza.Authentication.Utils;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using AppException = appointza.Utils.AppException;

namespace appointza.Authentication.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly ILogger<AuthController> logger;
        private readonly AuthService authService;
        private readonly RequestState requestState;

        public AuthController(
            ILogger<AuthController> logger,
            AuthService authService,
            RequestState requestState)
        {
            this.logger = logger;
            this.authService = authService;
            this.requestState = requestState;
        }

        [HttpPost("Register")]
        public async Task<ActionResult<ActionRes<UsersContext>>> Register(ActionReq<RegisterRequest> req)
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                if (req?.item == null)
                {
                    return BadRequest(ApiErrorResponse.Client("Validation failed", "Registration data is required.", HttpContext));
                }
                result.item = await authService.Register(req.item);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "Registration rejected: {Code}", ex.code);
                return BadRequest(ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during registration");
                return BadRequest(ApiErrorResponse.Safe("Registration failed", HttpContext));
            }
            return Ok(result);
        }

        [HttpPost("GetOtp")]
        public async Task<ActionResult<ActionRes<GetOtpResponse>>> GetOtp([FromBody] ActionReq<GetOtpRequest> req)
        {
            ActionRes<GetOtpResponse> result = new ActionRes<GetOtpResponse>();
            try
            {
                if (req?.item == null)
                {
                    return BadRequest(ApiErrorResponse.Client("Mobile number is required.", HttpContext));
                }
                result.item = await authService.GetOtp(req.item);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "GetOtp rejected: {Code}", ex.code);
                return BadRequest(new { title = ex.Message, message = ex.Message, key = ex.key, traceId = ApiErrorResponse.TraceId(HttpContext) });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error getting OTP");
                return BadRequest(ApiErrorResponse.Safe("Failed to get OTP", HttpContext));
            }
            return Ok(result);
        }

        [HttpPost("Login")]
        public async Task<ActionResult<ActionRes<UsersContext>>> Login(ActionReq<LoginRequest> req)
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                if (req?.item == null)
                {
                    return BadRequest(ApiErrorResponse.Client("Validation failed", "Login data is required.", HttpContext));
                }
                result.item = await authService.Login(req.item);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "Login rejected: {Code}", ex.code);
                return BadRequest(ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during login");
                return StatusCode(500, ApiErrorResponse.Safe("Login failed", HttpContext));
            }
            return Ok(result);
        }

        [HttpPost("RefreshToken")]
        public async Task<ActionResult<ActionRes<UsersContext>>> RefreshToken(ActionReq<RefreshTokenRequest> req)
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                if (req?.item == null)
                {
                    return BadRequest(ApiErrorResponse.Client("Validation failed", "Refresh token is required.", HttpContext));
                }
                result.item = await authService.RefreshToken(req.item);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "Token refresh rejected");
                return BadRequest(ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error refreshing token");
                return BadRequest(ApiErrorResponse.Safe("Token refresh failed", HttpContext));
            }
            return Ok(result);
        }

        /// <summary>
        /// Any logged-in user can ask "am I a super admin?". The answer comes from users.isfactory in the
        /// database (never from the client or the token), so the UI can refresh a stale/old session.
        /// </summary>
        [HttpGet("SuperAdminStatus")]
        [Authenticate]
        public async Task<ActionResult<ActionRes<SuperAdminStatus>>> SuperAdminStatus()
        {
            var userContext = requestState.usercontext;
            if (userContext == null || userContext.userid <= 0)
            {
                return Unauthorized(new { message = "Unauthorized" });
            }
            var isSuperAdmin = await HttpContext.RequestServices
                .GetRequiredService<appointza.Services.SuperAdminService>()
                .IsSuperAdminUser(userContext.userid);
            return Ok(new ActionRes<SuperAdminStatus>
            {
                item = new SuperAdminStatus { issuperadmin = isSuperAdmin, userid = userContext.userid }
            });
        }

        [HttpGet("ValidateToken")]
        [Authenticate]
        public async Task<ActionResult<ActionRes<UsersContext>>> ValidateToken()
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                var userContext = requestState.usercontext;
                if (userContext == null || userContext.userid <= 0)
                {
                    return Unauthorized(new { message = "Unauthorized" });
                }
                // Always report the live (database) super admin state, not the possibly stale JWT claim.
                userContext.issuperadmin = await HttpContext.RequestServices
                    .GetRequiredService<appointza.Services.SuperAdminService>()
                    .IsSuperAdminUser(userContext.userid);
                result.item = userContext;
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "Token validation rejected");
                return BadRequest(ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error validating token");
                return BadRequest(ApiErrorResponse.Safe("Token validation failed", HttpContext));
            }
            return Ok(result);
        }

        /// <summary>Screen 2 — create business org for an authenticated user with no organisation yet.</summary>
        [HttpPost("CompleteBusinessOnboarding")]
        [Authenticate]
        public async Task<ActionResult<ActionRes<UsersContext>>> CompleteBusinessOnboarding(
            ActionReq<CompleteBusinessOnboardingRequest>? req)
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                if (requestState.usercontext == null || requestState.usercontext.userid <= 0)
                {
                    return Unauthorized(new { message = "Unauthorized" });
                }

                result.item = await authService.CompleteBusinessOnboarding(
                    req?.item ?? new CompleteBusinessOnboardingRequest());
                return Ok(result);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "CompleteBusinessOnboarding rejected");
                return BadRequest(ApiErrorResponse.Client(ex.Message, HttpContext));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "CompleteBusinessOnboarding failed");
                return BadRequest(ApiErrorResponse.Safe("Could not create business profile", HttpContext));
            }
        }

        [HttpPost("GoogleLogin")]
        public async Task<ActionResult<ActionRes<UsersContext>>> GoogleLogin(ActionReq<GoogleLoginRequest> req)
        {
            ActionRes<UsersContext> result = new ActionRes<UsersContext>();
            try
            {
                if (req == null || req.item == null)
                {
                    logger.LogError("GoogleLogin request or item is null");
                    return BadRequest(ApiErrorResponse.Client("Validation failed", "Invalid request format", HttpContext));
                }

                result.item = await authService.GoogleLogin(req.item);
            }
            catch (AppException ex)
            {
                logger.LogWarning(ex, "GoogleLogin rejected: {Code}", ex.code);
                return BadRequest(new { title = ex.Message, message = ex.Message, key = ex.key, traceId = ApiErrorResponse.TraceId(HttpContext) });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during Google login");
                return BadRequest(ApiErrorResponse.Safe("Google login failed", HttpContext));
            }
            return Ok(result);
        }



        [HttpGet("partner-data")]
        public IActionResult GetPartnerData()
        {
            var company = HttpContext.Items["CallingCompany"]?.ToString();

            if (company != "appointza")
                return Forbid();

            return Ok("Secure data for Appointza");
        }


        [ApiController]
        [Route("api/b2b/partners")]
        public class PartnerController : ControllerBase
        {
            [HttpGet("data")]
            public IActionResult GetData()
            {
                var company = HttpContext.Items["CallingCompany"];
                return Ok($"Called by {company}");
            }
        }


    }
}
