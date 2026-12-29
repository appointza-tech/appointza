using appointza.Authentication.Utils;
using Microsoft.AspNetCore.Mvc;
using appointza.Models;
using appointza.Services;
using appointza.Utils;

namespace appointza.ApiControllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authenticate]
    public class PaymentController : ControllerBase
    {
        private readonly PaymentService paymentService;
        private readonly ILogger<PaymentController> logger;
        private readonly IConfiguration configuration;

        public PaymentController(PaymentService paymentService, ILogger<PaymentController> logger, IConfiguration configuration)
        {
            this.paymentService = paymentService;
            this.logger = logger;
            this.configuration = configuration;
        }

        [HttpPost("CreateOrder")]
        public async Task<ActionResult<CreatePaymentOrderRes>> CreateOrder([FromBody] CreatePaymentOrderReq req)
        {
            try
            {
                if (req == null)
                {
                    logger.LogWarning("CreateOrder: Request is null");
                    return BadRequest(new 
                    { 
                        error = "Invalid request",
                        message = "Request body is null"
                    });
                }

                // Validate required fields
                if (req.organizationid <= 0)
                {
                    return BadRequest(new 
                    { 
                        error = "Validation error",
                        message = "Organization ID is required and must be greater than 0"
                    });
                }

                if (req.amount <= 0)
                {
                    return BadRequest(new 
                    { 
                        error = "Validation error",
                        message = "Amount must be greater than 0"
                    });
                }

                if (req.userid <= 0)
                {
                    return BadRequest(new 
                    { 
                        error = "Validation error",
                        message = "User ID is required"
                    });
                }

                logger.LogInformation("CreateOrder: Creating order for organization {OrgId}, location {LocId}, amount {Amount}, user {UserId}", 
                    req.organizationid, req.organisationlocationid, req.amount, req.userid);

                var result = await paymentService.CreatePaymentOrder(req);
                return Ok(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error creating payment order: {Message}\nStackTrace: {StackTrace}", ex.Message, ex.StackTrace);
                
                // Return error details in response for debugging
                return BadRequest(ApiErrorResponse.Client(
                    "Failed to create payment order",
                    ApiErrorResponse.MessageOrSafe(ex, "Failed to create payment order."),
                    HttpContext));
            }
        }

        [HttpPost("VerifyPayment")]
        public async Task<ActionResult<VerifyPaymentRes>> VerifyPayment([FromBody] VerifyPaymentReq req)
        {
            try
            {
                if (req == null)
                {
                    return BadRequest(new VerifyPaymentRes 
                    { 
                        isvalid = false, 
                        message = "Invalid request" 
                    });
                }

                var result = await paymentService.VerifyPayment(req);
                return Ok(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error verifying payment");
                return BadRequest(new VerifyPaymentRes 
                { 
                    isvalid = false, 
                    message = ApiErrorResponse.MessageOrSafe(ex, "Request failed.") 
                });
            }
        }

        /// <summary>
        /// Razorpay server-to-server webhook for payment.captured / payment.failed reconciliation.
        /// Configure Razorpay:WebhookSecret in appsettings/environment and point Razorpay Dashboard webhook to /api/Payment/Webhook.
        /// </summary>
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpPost("Webhook")]
        public async Task<IActionResult> Webhook()
        {
            var webhookSecret = configuration["Razorpay:WebhookSecret"]?.Trim();
            if (string.IsNullOrEmpty(webhookSecret))
            {
                logger.LogWarning("Razorpay webhook received but Razorpay:WebhookSecret is not configured.");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Webhook secret not configured." });
            }

            string rawBody;
            using (var reader = new StreamReader(Request.Body, System.Text.Encoding.UTF8))
            {
                rawBody = await reader.ReadToEndAsync();
            }

            var signature = Request.Headers["X-Razorpay-Signature"].FirstOrDefault() ?? "";
            if (!PaymentService.VerifyWebhookSignature(rawBody, signature, webhookSecret))
            {
                logger.LogWarning("Razorpay webhook rejected due to invalid signature.");
                return Unauthorized(new { error = "Invalid webhook signature." });
            }

            try
            {
                var outcome = await paymentService.HandleWebhookEventAsync(rawBody);
                return Ok(new { ok = true, outcome });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error processing Razorpay webhook");
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Webhook processing failed." });
            }
        }
    }
}

