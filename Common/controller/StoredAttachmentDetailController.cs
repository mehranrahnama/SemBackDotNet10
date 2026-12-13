using Common.controller.dto.response;
using Common.enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;

namespace Common.controller;

[ApiController]
[Route("api/v1/files")]
[Authorize(Policy = "SemRequestUriAccess")]
public sealed class StoredAttachmentDetailController(SemDbContext db, AttachmentOwnerAccess ownerAccess) : ControllerBase
{
    private const string DownloadRoute = StoredAttachmentControllerService.DownloadRoute;
    private const long MaxDownloadBytes = StoredAttachmentControllerService.MaxFileBytes;

    [HttpGet("detail/entity/{entityName}/{entityId}")]
    public async Task<IActionResult> GetFilesDetail(EntityNames entityName, string entityId, CancellationToken ct)
    {
        if (!Enum.IsDefined(entityName) || entityId.Length is 0 or > 50)
            return BadRequest();

        var owner = await ownerAccess.CheckStoredAsync(entityName, entityId, ct);
        if (owner == AttachmentOwnerResult.Forbidden) return Forbid();
        if (owner != AttachmentOwnerResult.Allowed) return NotFound();

        var resource = entityName.ToString();
        var rows = await db.Database.SqlQuery<StoredAttachmentResDto>($"""
            SELECT a.attachment_id AS Id, a.entity_id AS EntityId, a.file_name AS FileName,
                   a.file_type AS FileType, a.file_size AS FileSize, a.description AS Description,
                   CASE WHEN a.file_id IS NOT NULL THEN 'available' END AS DownloadUrl, a.created_by AS CreatedBy,
                   a.modified_by AS ModifiedBy
            FROM attach.stored_attachment a
            WHERE a.resource = {resource} AND a.entity_id = {entityId}
            """).OrderBy(a => a.Id).ToListAsync(ct);
        foreach (var row in rows)
            if (row.DownloadUrl is not null)
                row.DownloadUrl = Url.RouteUrl(DownloadRoute, new { attachmentId = row.Id });
        return Ok(rows);
    }

    [HttpGet("download/file/{attachmentId:long}", Name = DownloadRoute)]
    public async Task<IActionResult> GetFile(long attachmentId, CancellationToken ct)
    {
        if (attachmentId <= 0) return NotFound();
        var row = await db.Database.SqlQuery<FileOwner>($"""
            SELECT a.resource AS Resource, a.entity_id AS EntityId
            FROM attach.stored_attachment a WHERE a.attachment_id = {attachmentId}
            """).SingleOrDefaultAsync(ct);
        if (row is null || !Enum.TryParse<EntityNames>(row.Resource, out var resource) || resource.ToString() != row.Resource)
            return NotFound();
        var owner = await ownerAccess.CheckStoredAsync(resource, row.EntityId, ct);
        if (owner == AttachmentOwnerResult.Forbidden) return Forbid();
        if (owner != AttachmentOwnerResult.Allowed) return NotFound();

        var file = await db.Database.SqlQuery<FileData>($"""
            SELECT a.file_name AS FileName, DATALENGTH(f.data) AS ByteCount,
                   CASE WHEN DATALENGTH(f.data) <= {MaxDownloadBytes} THEN f.data END AS Data
            FROM attach.stored_attachment a
            JOIN attach.stored_file f ON f.file_id = a.file_id
            WHERE a.attachment_id = {attachmentId} AND a.resource = {row.Resource} AND a.entity_id = {row.EntityId}
            """).SingleOrDefaultAsync(ct);
        if (file?.ByteCount > MaxDownloadBytes) return StatusCode(413);
        if (file?.Data is not byte[] data) return NotFound();
        var name = file.FileName;
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\'))
            name = "attachment.bin";
        return File(data, "application/octet-stream", name);
    }

    private sealed class FileOwner
    {
        public string? Resource { get; set; }
        public string EntityId { get; set; } = string.Empty;
    }

    private sealed class FileData
    {
        public string? FileName { get; set; }
        public long? ByteCount { get; set; }
        public byte[]? Data { get; set; }
    }
}
