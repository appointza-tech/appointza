using appointza.Authentication.Utils;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace appointza.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authenticate]
    public class FilesController : ControllerBase
    {
        ILogger<FilesController> logger;
        FilesService filesService;
        public FilesController(ILogger<FilesController> logger, FilesService filesService)
        {
            this.logger = logger;
            this.filesService = filesService;
        }
        [HttpGet("Entity")]
        public async Task<ActionResult<ActionRes<Files>>> Entity()
        {
            ActionRes<Files> result = new ActionRes<Files>()
            {
               item = new Files()
            };

            return Ok(result);
        }
        [Authenticate]
        [HttpPost("Select")]
        public async Task<ActionResult<ActionRes<List<Files>>>> Select(ActionReq<FilesSelectReq> req)
        {
            ActionRes<List<Files>> result = new ActionRes<List<Files>>();

            result.item = await filesService.Select(req?.item);

            return Ok(result);
        }
        [HttpPost("Insert")]
        public async Task<ActionResult<ActionRes<Files>>> Insert(ActionReq<Files> req)
        {
            ActionRes<Files> result = new ActionRes<Files>();

            result.item = await filesService.Insert(req.item);

            return Ok(result);
        }
        [HttpPost("Update")]
        public async Task<ActionResult<ActionRes<Files>>> Update(ActionReq<Files> req)
        {
            ActionRes<Files> result = new ActionRes<Files>();

            result.item = await filesService.Update(req.item);

            return Ok(result);
        }
        [HttpPost("Save")]
        public async Task<ActionResult<ActionRes<Files>>> Save(ActionReq<Files> req)
        {
            ActionRes<Files> result = new ActionRes<Files>();

            if(req.item.id > 0){
                result.item = await filesService.Update(req.item);
            }else{
                result.item = await filesService.Insert(req.item);
            }

            return Ok(result);
        }
        [HttpPost("Delete")]
        public async Task<ActionResult<ActionRes<bool>>> Delete(ActionReq<FilesDeleteReq> req)
        {
            ActionRes<bool> result = new ActionRes<bool>();

            result.item = await filesService.Delete(req.item);

            return Ok(result);
        }
        [HttpPost("Upload")]
        public async Task<ActionResult<ActionRes<List<long>>>> Upload(List<IFormFile> files)
        {
            ActionRes<List<long>> response = new ActionRes<List<long>>();
            response.item = await filesService.Upload(files);
            return Ok(response);
        }
        [AllowAnonymous]
        [HttpGet("Get")]
        public async Task<IActionResult> Get(int id, int? w = null, bool raw = false)
        {
            Files file = await filesService.Get(id);
            var content = file.content ?? Array.Empty<byte>();
            if (content.Length == 0)
            {
                return NotFound();
            }

            var fileType = file.type;
            var resized = false;
            var variant = "";
            if (FileThumbnail.IsResizable(file.type)
                && ((w.HasValue && w.Value > 0) || (!raw && content.Length > FileThumbnail.AutoOptimizeThresholdBytes)))
            {
                var requested = w is > 0 ? w.Value : FileThumbnail.DetailWidth;
                var width = FileThumbnail.NormalizeWidth(requested);
                variant = $"-w{width}";
                var thumbnail = await FileThumbnail.GetAsync(file.id, file.version, file.type, content, width);
                if (thumbnail != null)
                {
                    content = thumbnail;
                    fileType = "jpg";
                    resized = true;
                }
            }

            var etag = $"\"file-{file.id}-v{file.version}-b{content.Length}{variant}\"";
            var ifNoneMatch = Request.Headers.IfNoneMatch.ToString();
            if (!string.IsNullOrWhiteSpace(ifNoneMatch)
                && ifNoneMatch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Any(value => string.Equals(value, etag, StringComparison.Ordinal)))
            {
                Response.Headers.ETag = etag;
                Response.Headers.CacheControl = "public, max-age=86400";
                return StatusCode(StatusCodes.Status304NotModified);
            }

            Stream stream = new MemoryStream(content);
            var contentType = ResolveContentType(fileType);
            Response.Headers.ETag = etag;
            Response.Headers.CacheControl = "public, max-age=86400";
            if (resized)
                return File(stream, contentType, enableRangeProcessing: true);
            return File(stream, contentType, $"{file.id}.{file.type}", enableRangeProcessing: true);
        }

        private static string ResolveContentType(string? fileType)
        {
            return (fileType ?? "").Trim().ToLowerInvariant() switch
            {
                "png" => "image/png",
                "jpg" or "jpeg" => "image/jpeg",
                "gif" => "image/gif",
                "webp" => "image/webp",
                "svg" => "image/svg+xml",
                "pdf" => "application/pdf",
                _ => "application/octet-stream",
            };
        }
    }
}
