using System.Data;
using System.Globalization;
using System.IO.Compression;
using Common.controller.dto.request;
using Common.controller.dto.response;
using Common.enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SemBackDotNet10.Data;
using SemBackDotNet10.service.impl;

namespace Common.controller;

public sealed class StoredAttachmentHttpException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class StoredAttachmentControllerService(
    SemDbContext db, AttachmentOwnerAccess owners, ICurrentUser user, TimeProvider clock)
    : IStoredAttachmentControllerService
{
    internal const long MaxFileBytes = 32L * 1024 * 1024;
    internal const long MaxZipEntries = 512;
    internal const string DownloadRoute = "StoredAttachmentDownload";

    public async Task<StoredAttachmentResDto> CreateAttachmentAsync(CreateAttachmentDto dto, IFormFile? file, CancellationToken ct)
    {
        if (dto.EntityName is not { } resource || !Enum.IsDefined(resource) ||
            dto.EntityId is not { Length: > 0 and <= 50 } entityId)
            throw new StoredAttachmentHttpException(400, "A valid entityName and entityId are required.");
        ValidateDescription(dto.Description);
        // Preflight before opening the upload stream; repeat inside the write transaction.
        await RequireOwnerAsync(resource, entityId, ct);
        var upload = await ReadUploadAsync(file, ct);
        return await InTransactionAsync(async () =>
        {
            await RequireOwnerAsync(resource, entityId, ct);
            var actor = user.Id;
            var now = clock.GetUtcNow().UtcDateTime;
            var resourceName = resource.ToString();
            var nextRow = await db.Database.SqlQuery<int>($"""
                SELECT COALESCE(MAX(row_no), 0) + 1 AS [Value]
                FROM attach.stored_attachment WITH (UPDLOCK, HOLDLOCK)
                WHERE resource = {resourceName} AND entity_id = {entityId}
                """).SingleAsync(ct);
            var fileId = upload is null ? (long?)null : await InsertFileAsync(upload, ct);
            var id = await InsertIdentityAsync("""
                INSERT INTO attach.stored_attachment
                    (resource, entity_id, row_no, description, file_name, file_type, file_size,
                     file_id, created_by, modified_by, created_date, modified_date, version)
                OUTPUT INSERTED.attachment_id
                VALUES (@resource, @entity, @row, @description, @name, @type, @size,
                        @file, @actor, @actor, @now, @now, 0)
                """, ct, ("@resource", DbType.String, resourceName), ("@entity", DbType.String, entityId),
                ("@row", DbType.Int32, nextRow), ("@description", DbType.String, dto.Description),
                ("@name", DbType.String, upload?.Name), ("@type", DbType.String, upload?.ContentType),
                ("@size", DbType.Int64, upload?.Size), ("@file", DbType.Int64, fileId),
                ("@actor", DbType.Int64, actor), ("@now", DbType.DateTime2, now));
            return new StoredAttachmentResDto
            {
                Id = id, EntityId = entityId, Description = dto.Description,
                FileName = upload?.Name, FileType = upload?.ContentType, FileSize = upload?.Size,
                CreatedBy = actor, ModifiedBy = actor
            };
        }, ct);
    }

    public Task EditAsync(EditAttachmentDto dto, IFormFile? file, CancellationToken ct)
    {
        if (dto.Id is not > 0) throw new StoredAttachmentHttpException(400, "A valid id is required.");
        ValidateDescription(dto.Description);
        // Like Java, dto.EntityId does not move or authorize the attachment.
        var id = dto.Id.Value;
        return InTransactionAsync(async () =>
        {
            var row = await RequireAttachmentAsync(id, ct);
            var remove = dto.RemoveFile == true;
            var upload = remove ? null : await ReadUploadAsync(file, ct);
            var actor = user.Id;
            var now = clock.GetUtcNow().UtcDateTime;
            if (remove || upload is not null)
            {
                var newFileId = upload is null ? (long?)null : await InsertFileAsync(upload, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE attach.stored_attachment
                    SET description = {dto.Description}, file_id = {newFileId}, file_name = {upload?.Name},
                        file_type = {upload?.ContentType}, file_size = {upload?.Size}, modified_by = {actor},
                        modified_date = {now}, version = COALESCE(version, 0) + 1
                    WHERE attachment_id = {id}
                    """, ct);
                await DeleteUnreferencedFileAsync(row.FileId, ct);
            }
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE attach.stored_attachment SET description = {dto.Description},
                        modified_by = {actor}, modified_date = {now}, version = COALESCE(version, 0) + 1
                    WHERE attachment_id = {id}
                    """, ct);
            return true;
        }, ct);
    }

    public Task DeleteByIdAsync(long attachmentId, CancellationToken ct) => InTransactionAsync(async () =>
    {
        var row = await RequireAttachmentAsync(attachmentId, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM attach.stored_attachment WHERE attachment_id = {attachmentId}
            """, ct);
        await DeleteUnreferencedFileAsync(row.FileId, ct);
        return true;
    }, ct);

    public async Task<DownloadFileResDto> GetFilesAsync(long entityId, EntityNames entityName, CancellationToken ct)
    {
        if (!Enum.IsDefined(entityName) || entityId <= 0) throw Missing();
        var key = entityId.ToString(CultureInfo.InvariantCulture);
        var resource = entityName.ToString();
        var rows = await InTransactionAsync(async () =>
        {
            await RequireOwnerAsync(entityName, key, ct);
            var size = await db.Database.SqlQuery<ZipSize>($"""
                SELECT COUNT_BIG(*) AS AttachmentCount,
                       COALESCE(SUM(DATALENGTH(f.data)), CONVERT(bigint, 0)) AS ByteCount
                FROM attach.stored_attachment a
                LEFT JOIN attach.stored_file f ON f.file_id = a.file_id
                WHERE a.resource = {resource} AND a.entity_id = {key}
                """).SingleAsync(ct);
            if (size.AttachmentCount == 0) throw Missing();
            ValidateZipSize(size.AttachmentCount, size.ByteCount);
            // Serializable isolation keeps the measured byte count valid until the payload is read.
            return await db.Database.SqlQuery<ZipFile>($"""
                SELECT a.attachment_id AS Id, a.file_name AS FileName, f.data AS Data
                FROM attach.stored_attachment a JOIN attach.stored_file f ON f.file_id = a.file_id
                WHERE a.resource = {resource} AND a.entity_id = {key} AND f.data IS NOT NULL
                """).OrderBy(row => row.Id).ToListAsync(ct);
        }, ct);
        return MakeZip(rows, ct);
    }

    internal static void ValidateZipSize(long entries, long bytes)
    {
        if (entries > MaxZipEntries || bytes > MaxFileBytes)
            throw new StoredAttachmentHttpException(413, "Attachments exceed the ZIP download limit.");
    }

    internal static DownloadFileResDto MakeZip(IEnumerable<ZipFile> rows, CancellationToken ct)
    {
        var output = new MemoryStream();
        try
        {
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var row in rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var name = IsSafeName(row.FileName) ? row.FileName : "file";
                    var entry = zip.CreateEntry($"{row.Id.ToString(CultureInfo.InvariantCulture)}_{name}");
                    using var stream = entry.Open();
                    stream.Write(row.Data);
                }
            output.Position = 0;
            return new DownloadFileResDto { Data = output, FileSize = output.Length, FileName = "attached-files.zip" };
        }
        catch { output.Dispose(); throw; }
    }

    private async Task RequireOwnerAsync(EntityNames resource, string key, CancellationToken ct)
    {
        var result = await owners.CheckStoredAsync(resource, key, ct);
        if (result == AttachmentOwnerResult.Forbidden)
            throw new StoredAttachmentHttpException(403, "Attachment owner access denied.");
        if (result != AttachmentOwnerResult.Allowed) throw Missing();
    }

    private async Task<AttachmentRow> RequireAttachmentAsync(long id, CancellationToken ct)
    {
        if (id <= 0) throw Missing();
        var row = await db.Database.SqlQuery<AttachmentRow>($"""
            SELECT resource AS Resource, entity_id AS EntityId, file_id AS FileId
            FROM attach.stored_attachment WITH (UPDLOCK, HOLDLOCK) WHERE attachment_id = {id}
            """).SingleOrDefaultAsync(ct);
        if (row is null || !Enum.TryParse<EntityNames>(row.Resource, out var resource) ||
            !Enum.IsDefined(resource) || resource.ToString() != row.Resource) throw Missing();
        await RequireOwnerAsync(resource, row.EntityId, ct);
        return row;
    }

    private async Task DeleteUnreferencedFileAsync(long? id, CancellationToken ct)
    {
        if (id is null) return;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM attach.stored_file WHERE file_id = {id.Value}
                AND NOT EXISTS (SELECT 1 FROM attach.stored_attachment WHERE file_id = {id.Value})
            """, ct);
    }

    private Task<long> InsertFileAsync(Upload file, CancellationToken ct) => InsertIdentityAsync("""
        INSERT INTO attach.stored_file (data) OUTPUT INSERTED.file_id VALUES (@data)
        """, ct, ("@data", DbType.Binary, file.Data));

    private async Task<long> InsertIdentityAsync(string sql, CancellationToken ct,
        params (string Name, DbType Type, object? Value)[] values)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = sql;
        if (db.Database.GetCommandTimeout() is int timeout) command.CommandTimeout = timeout;
        foreach (var (name, type, value) in values)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.DbType = type;
            parameter.Value = value ?? DBNull.Value;
            if (type == DbType.Binary) parameter.Size = -1; // SQL Server varbinary(max)
            command.Parameters.Add(parameter);
        }
        return (long)(await command.ExecuteScalarAsync(ct)
            ?? throw new InvalidOperationException("Attachment insert did not return an identity."));
    }

    private Task<T> InTransactionAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        var commitStarted = false;
        return db.Database.CreateExecutionStrategy().ExecuteAsync<T>(async _ =>
        {
            // A lost commit acknowledgement must not replay a create/replace/delete.
            if (commitStarted) throw new InvalidOperationException("Attachment transaction commit outcome is unknown.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var result = await action();
            commitStarted = true;
            await transaction.CommitAsync(ct);
            return result;
        }, ct);
    }

    internal static void ValidateDescription(string? value)
    {
        if (value is { Length: > 500 })
            throw new StoredAttachmentHttpException(400, "Description exceeds 500 characters.");
    }

    internal static async Task<Upload?> ReadUploadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return null;
        if (file.Length > MaxFileBytes) throw new StoredAttachmentHttpException(413, "File exceeds the upload limit.");
        if (!IsSafeName(file.FileName) || file.FileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(file.ContentType) || file.ContentType.Length > 100 || file.ContentType.Any(char.IsControl))
            throw new StoredAttachmentHttpException(400, "Invalid file name or content type.");
        try
        {
            await using var input = file.OpenReadStream();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int count;
            while ((count = await input.ReadAsync(buffer, ct)) != 0)
            {
                if (output.Length + count > MaxFileBytes)
                    throw new StoredAttachmentHttpException(413, "File exceeds the upload limit.");
                output.Write(buffer, 0, count);
            }
            if (file.Length != output.Length) throw new IOException("Unexpected upload size.");
            return new Upload(file.FileName, file.ContentType, output.ToArray());
        }
        catch (IOException) { throw new StoredAttachmentHttpException(400, "Could not read the uploaded file."); }
    }

    private static bool IsSafeName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 100 &&
        !name.Contains('/') && !name.Contains('\\') && !name.Contains(':') && !name.Contains("..") && !name.Any(char.IsControl);

    private static StoredAttachmentHttpException Missing() => new(404, "Attachment or attachment owner not found.");
    internal sealed record Upload(string Name, string ContentType, byte[] Data) { public long Size => Data.LongLength; }
    internal sealed class ZipFile
    {
        public long Id { get; set; }
        public string? FileName { get; set; }
        public byte[] Data { get; set; } = [];
    }
    private sealed class ZipSize { public long AttachmentCount { get; set; } public long ByteCount { get; set; } }
    private sealed class AttachmentRow
    {
        public string? Resource { get; set; }
        public string EntityId { get; set; } = string.Empty;
        public long? FileId { get; set; }
    }
}
