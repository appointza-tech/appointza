using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Models.Hospitality;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appointza.Controllers
{
    /// <summary>Nearby places for stays, entered by the owner per location.</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authenticate]
    public class OrganisationNearbyPlaceController : ControllerBase
    {
        readonly ILogger<OrganisationNearbyPlaceController> logger;
        readonly OrganisationNearbyPlaceService nearbyPlaceService;

        public OrganisationNearbyPlaceController(
            ILogger<OrganisationNearbyPlaceController> logger,
            OrganisationNearbyPlaceService nearbyPlaceService)
        {
            this.logger = logger;
            this.nearbyPlaceService = nearbyPlaceService;
        }

        ActionResult<ActionRes<T>> Fail<T>(Exception ex, string action)
        {
            if (ex is UnauthorizedAccessException)
                return StatusCode(StatusCodes.Status403Forbidden, new ActionRes<T> { error = "Unauthorized" });
            if (ex is NearbyPlacesUnavailableException)
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new ActionRes<T> { error = ex.Message });
            if (ex is ArgumentException)
                return BadRequest(new ActionRes<T> { error = ex.Message });
            logger.LogError(ex, "Nearby places {Action} failed", action);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new ActionRes<T> { error = ApiErrorResponse.MessageOrSafe(ex, "Request failed.") });
        }

        [HttpPost("Select")]
        public async Task<ActionResult<ActionRes<List<OrganisationLocationNearbyPlace>>>> Select(
            ActionReq<NearbyPlaceSelectReq>? req)
        {
            try
            {
                var items = await nearbyPlaceService.SelectForAdmin(req?.item ?? new NearbyPlaceSelectReq());
                return Ok(new ActionRes<List<OrganisationLocationNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<OrganisationLocationNearbyPlace>>(ex, "Select");
            }
        }

        [HttpPost("Save")]
        public async Task<ActionResult<ActionRes<List<OrganisationLocationNearbyPlace>>>> Save(
            ActionReq<NearbyPlaceSaveReq>? req)
        {
            try
            {
                var items = await nearbyPlaceService.Save(req?.item ?? new NearbyPlaceSaveReq());
                return Ok(new ActionRes<List<OrganisationLocationNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<OrganisationLocationNearbyPlace>>(ex, "Save");
            }
        }

        [HttpPost("Delete")]
        public async Task<ActionResult<ActionRes<List<OrganisationLocationNearbyPlace>>>> Delete(
            ActionReq<NearbyPlaceIdReq>? req)
        {
            try
            {
                var items = await nearbyPlaceService.Delete(req?.item ?? new NearbyPlaceIdReq());
                return Ok(new ActionRes<List<OrganisationLocationNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<OrganisationLocationNearbyPlace>>(ex, "Delete");
            }
        }

        [HttpPost("SetVisibility")]
        public async Task<ActionResult<ActionRes<List<OrganisationLocationNearbyPlace>>>> SetVisibility(
            ActionReq<NearbyPlaceVisibilityReq>? req)
        {
            try
            {
                var items = await nearbyPlaceService.SetVisibility(req?.item ?? new NearbyPlaceVisibilityReq());
                return Ok(new ActionRes<List<OrganisationLocationNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<OrganisationLocationNearbyPlace>>(ex, "SetVisibility");
            }
        }

        [HttpPost("Reorder")]
        public async Task<ActionResult<ActionRes<List<OrganisationLocationNearbyPlace>>>> Reorder(
            ActionReq<NearbyPlaceReorderReq>? req)
        {
            try
            {
                var items = await nearbyPlaceService.Reorder(req?.item ?? new NearbyPlaceReorderReq());
                return Ok(new ActionRes<List<OrganisationLocationNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<OrganisationLocationNearbyPlace>>(ex, "Reorder");
            }
        }

        /// <summary>Public list of visible nearby places for a location.</summary>
        [AllowAnonymous]
        [HttpGet("Public")]
        public async Task<ActionResult<ActionRes<List<PublicNearbyPlace>>>> Public(
            [FromQuery] long locationId,
            [FromQuery] long organisationId = 0)
        {
            try
            {
                var items = await nearbyPlaceService.SelectPublic(locationId, organisationId);
                return Ok(new ActionRes<List<PublicNearbyPlace>> { item = items });
            }
            catch (Exception ex)
            {
                return Fail<List<PublicNearbyPlace>>(ex, "Public");
            }
        }
    }
}
