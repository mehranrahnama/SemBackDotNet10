using Common.controller.dto.request;
using Common.controller.dto.response;
using Common.enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
namespace Common.controller;
[ApiController,Route("api/v1/files"),Authorize(Policy="SemRequestUriAccess")]
public sealed class StoredAttachmentController(IStoredAttachmentControllerService service):ControllerBase
{
    [HttpPost("upload"),Consumes("multipart/form-data")]
    public Task<IActionResult> CreateAttachment([FromForm] CreateAttachmentDto dto, IFormFile? file, CancellationToken ct)
        => Respond(async () =>
        {
            var result = await service.CreateAttachmentAsync(dto, file, ct);
            if (result.FileSize is not null)
                result.DownloadUrl = Url.RouteUrl(StoredAttachmentControllerService.DownloadRoute, new { attachmentId = result.Id });
            return StatusCode(201, result);
        });

    [HttpGet("download/entity/{entityName}/{entityId:long}")]
    public Task<IActionResult> GetFiles(EntityNames entityName, long entityId, CancellationToken ct)
        => Respond(async () => Download(await service.GetFilesAsync(entityId, entityName, ct)));

    // Metadata and individual downloads are served by StoredAttachmentDetailController.
    [HttpDelete("file/{attachmentId:long}")]
    public Task<IActionResult> DeleteFile(long attachmentId, CancellationToken ct)
        => Respond(async () => { await service.DeleteByIdAsync(attachmentId, ct); return NoContent(); });

    [HttpPut("file"),Consumes("multipart/form-data")]
    public Task<IActionResult> EditFile([FromForm] EditAttachmentDto dto, IFormFile? file, CancellationToken ct)
        => Respond(async () => { await service.EditAsync(dto, file, ct); return Ok(); });

    private async Task<IActionResult> Respond(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (StoredAttachmentHttpException e) when (e.StatusCode == 403) { return Forbid(); }
        catch (StoredAttachmentHttpException e) { return Problem(statusCode: e.StatusCode, detail: e.Message); }
    }
    private IActionResult Download(DownloadFileResDto dto)
    {
        if(dto.Data is null || dto.FileName is null || dto.FileSize is null || dto.FileSize<0)
            throw new InvalidOperationException("Incomplete download service response.");
        Response.ContentLength=dto.FileSize.Value;
        return File(dto.Data,"application/octet-stream",dto.FileName);
    }
}
