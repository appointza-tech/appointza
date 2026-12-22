using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Mvc;

namespace appointza.ApiControllers
{
    [ApiController]
    [Route("api/WhatsAppDripSequence")]
    [Authenticate]
    public class WhatsAppDripSequenceController : ControllerBase
    {
        private readonly WhatsAppDripSequenceService _service;

        public WhatsAppDripSequenceController(WhatsAppDripSequenceService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<ActionRes<List<WhatsAppDripSequenceDto>>>> Select(
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            [FromQuery] int limit = 50,
            [FromQuery] int offset = 0)
        {
            try
            {
                var item = await _service.Select(new WhatsAppDripSequenceSelectReq
                {
                    search = search ?? "",
                    status = status ?? "",
                    limit = limit,
                    offset = offset,
                });
                return Ok(new ActionRes<List<WhatsAppDripSequenceDto>> { item = item });
            }
            catch (Exception ex) when (IsMissingDripSchema(ex))
            {
                // Schema not migrated yet — return empty so the CRM page still loads.
                return Ok(new ActionRes<List<WhatsAppDripSequenceDto>>
                {
                    item = new List<WhatsAppDripSequenceDto>()
                });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        private static bool IsMissingDripSchema(Exception ex)
        {
            var msg = ex.ToString();
            return msg.Contains("whatsapp_drip_", StringComparison.OrdinalIgnoreCase)
                && (msg.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("42P01", StringComparison.OrdinalIgnoreCase));
        }

        [HttpGet("{id:long}")]
        public async Task<ActionResult<ActionRes<WhatsAppDripSequenceDto>>> Get(long id)
        {
            try
            {
                var item = await _service.GetById(id);
                if (item == null) return NotFound(new { success = false, message = "Sequence not found." });
                return Ok(new ActionRes<WhatsAppDripSequenceDto> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost]
        public async Task<ActionResult<ActionRes<WhatsAppDripSequenceDto>>> Create(
            [FromBody] WhatsAppDripSequenceUpsertReq? body)
        {
            try
            {
                var item = await _service.Create(body ?? new WhatsAppDripSequenceUpsertReq());
                return Ok(new ActionRes<WhatsAppDripSequenceDto> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPut("{id:long}")]
        public async Task<ActionResult<ActionRes<WhatsAppDripSequenceDto>>> Update(
            long id,
            [FromBody] WhatsAppDripSequenceUpsertReq? body)
        {
            try
            {
                var req = body ?? new WhatsAppDripSequenceUpsertReq();
                req.id = id;
                var item = await _service.Update(id, req);
                return Ok(new ActionRes<WhatsAppDripSequenceDto> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("{id:long}/enroll")]
        public async Task<ActionResult<ActionRes<WhatsAppDripEnrollResult>>> EnrollLeads(
            long id,
            [FromBody] WhatsAppDripEnrollLeadsReq? body)
        {
            try
            {
                var item = await _service.EnrollLeads(id, body ?? new WhatsAppDripEnrollLeadsReq());
                return Ok(new ActionRes<WhatsAppDripEnrollResult> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("{id:long}/pause")]
        public async Task<ActionResult<ActionRes<WhatsAppDripSequenceDto>>> Pause(long id)
        {
            try
            {
                var item = await _service.Pause(id);
                return Ok(new ActionRes<WhatsAppDripSequenceDto> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("{id:long}/resume")]
        public async Task<ActionResult<ActionRes<WhatsAppDripSequenceDto>>> Resume(long id)
        {
            try
            {
                var item = await _service.Resume(id);
                return Ok(new ActionRes<WhatsAppDripSequenceDto> { item = item });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }

        [HttpPost("enrollments/{enrollmentId:long}/cancel")]
        public async Task<ActionResult<ActionRes<bool>>> CancelEnrollment(long enrollmentId)
        {
            try
            {
                await _service.CancelEnrollment(enrollmentId);
                return Ok(new ActionRes<bool> { item = true });
            }
            catch (Exception ex)
            {
                return BadRequest(ApiErrorResponse.FromCaught(ex, "Request failed.", HttpContext));
            }
        }
    }
}