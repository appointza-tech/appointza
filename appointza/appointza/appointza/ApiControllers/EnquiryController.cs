using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using appointza.Utils;

namespace appointza.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authenticate]
    public class EnquiryController : ControllerBase
    {
        ILogger<EnquiryController> logger;
        EnquiryService enquiryService;
        BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService;
        TenantAccessService tenantAccess;
        
        public EnquiryController(
            ILogger<EnquiryController> logger,
            EnquiryService enquiryService,
            BookingCrmEnquiryLinkService bookingCrmEnquiryLinkService,
            TenantAccessService tenantAccess)
        {
            this.logger = logger;
            this.enquiryService = enquiryService;
            this.bookingCrmEnquiryLinkService = bookingCrmEnquiryLinkService;
            this.tenantAccess = tenantAccess;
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
            var item = req?.item ?? new EnquirySelectReq();
            var scope = await tenantAccess.GetAsync();
            scope.ApplyEnquiryRead(item);

            if (item.organisation_id > 0)
            {
                await bookingCrmEnquiryLinkService.EnsureAppointmentCustomersAsLeadsAsync(item.organisation_id);
            }

            result.item = await enquiryService.Select(item);

            if (result.item != null && result.item.Count > 0 && item.organisation_id > 0)
            {
                await bookingCrmEnquiryLinkService.EnrichWithCustomerBookingInfoAsync(
                    item.organisation_id,
                    result.item);
            }

            return Ok(result);
        }

        [AllowAnonymous]
        [HttpPost("Insert")]
        public async Task<ActionResult<ActionRes<Enquiry>>> Insert(ActionReq<Enquiry> req)
        {
            ActionRes<Enquiry> result = new ActionRes<Enquiry>();

            try
            {
                logger.LogInformation("Enquiry Insert request received: Source={Source}", req.item?.source);
                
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

        [AllowAnonymous]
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

            try
            {
                result.item = await enquiryService.BulkImport(request);
            }
            catch (UnauthorizedAccessException)
            {
                throw;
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
