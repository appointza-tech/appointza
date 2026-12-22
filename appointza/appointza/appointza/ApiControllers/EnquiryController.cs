using appointza.Models;
using appointza.Services;
using Microsoft.AspNetCore.Mvc;
using appointza.Utils;

namespace appointza.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EnquiryController : ControllerBase
    {
        ILogger<EnquiryController> logger;
        EnquiryService enquiryService;
        BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService;
        
        public EnquiryController(
            ILogger<EnquiryController> logger,
            EnquiryService enquiryService,
            BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService)
        {
            this.logger = logger;
            this.enquiryService = enquiryService;
            this.bookingCrmEnquiryLinkService = bookingCrmEnquiryLinkService;
        }

        [HttpGet("Entity")]
        public async Task<ActionResult<ActionRes<Enquiry>>> Entity()
        {
            ActionRes<Enquiry> result = new ActionRes<Enquiry>()
            {
                item = new Enquiry()
            };

            return Ok(result);
        }

        [HttpPost("Select")]
        public async Task<ActionResult<ActionRes<List<Enquiry>>>> Select(ActionReq<EnquirySelectReq> req)
        {
            ActionRes<List<Enquiry>> result = new ActionRes<List<Enquiry>>();

            if (req.item != null && req.item.organisation_id > 0)
            {
                await bookingCrmEnquiryLinkService.EnsureAppointmentCustomersAsLeadsAsync(req.item.organisation_id);
            }

            result.item = await enquiryService.Select(req.item);

            if (req.item != null && req.item.organisation_id > 0 && result.item != null && result.item.Count > 0)
            {
                await bookingCrmEnquiryLinkService.EnrichWithCustomerBookingInfoAsync(
                    req.item.organisation_id,
                    result.item);
            }

            return Ok(result);
        }

        [HttpPost("Insert")]
        public async Task<ActionResult<ActionRes<Enquiry>>> Insert(ActionReq<Enquiry> req)
        {
            ActionRes<Enquiry> result = new ActionRes<Enquiry>();

            try
            {
                logger.LogInformation("Enquiry Insert request received: Name={Name}, Email={Email}, Source={Source}", 
                    req.item?.name, req.item?.email, req.item?.source);
                
                result.item = await enquiryService.Insert(req.item);
                
                logger.LogInformation("Enquiry Insert successful: ID={Id}", result.item?.id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error inserting enquiry: {Message}", ex.Message);
                return BadRequest(new { error = ApiErrorResponse.MessageOrSafe(ex, "Request failed."), message = "Failed to save enquiry. Please try again." });
            }

            return Ok(result);
        }

        [HttpPost("Update")]
        public async Task<ActionResult<ActionRes<Enquiry>>> Update(ActionReq<Enquiry> req)
        {
            ActionRes<Enquiry> result = new ActionRes<Enquiry>();

            result.item = await enquiryService.Update(req.item);

            return Ok(result);
        }

        [HttpPost("Save")]
        public async Task<ActionResult<ActionRes<Enquiry>>> Save(ActionReq<Enquiry> req)
        {
            ActionRes<Enquiry> result = new ActionRes<Enquiry>();

            if (req.item.id > 0)
            {
                result.item = await enquiryService.Update(req.item);
            }
            else
            {
                result.item = await enquiryService.Insert(req.item);
            }

            return Ok(result);
        }

        [HttpPost("Delete")]
        public async Task<ActionResult<ActionRes<bool>>> Delete(ActionReq<EnquiryDeleteReq> req)
        {
            ActionRes<bool> result = new ActionRes<bool>();

            result.item = await enquiryService.Delete(req.item);

            return Ok(result);
        }

        [HttpPost("BulkImport")]
        public async Task<ActionResult<ActionRes<EnquiryBulkImportRes>>> BulkImport(ActionReq<EnquiryBulkImportReq> req)
        {
            ActionRes<EnquiryBulkImportRes> result = new ActionRes<EnquiryBulkImportRes>();
            EnquiryBulkImportReq request = req?.item ?? new EnquiryBulkImportReq();

            if (request.items == null || request.items.Count == 0)
            {
                return BadRequest(new { message = "No contacts to import" });
            }

            if (request.items.Count > 500)
            {
                return BadRequest(new { message = "You can import up to 500 contacts at a time" });
            }

            if (request.organisation_id <= 0)
            {
                return BadRequest(new { message = "Organisation is required" });
            }

            try
            {
                result.item = await enquiryService.BulkImport(request);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error bulk importing enquiries: {Message}", ex.Message);
                return BadRequest(new { error = ApiErrorResponse.MessageOrSafe(ex, "Request failed."), message = "Failed to import contacts. Please try again." });
            }

            return Ok(result);
        }
    }
}

