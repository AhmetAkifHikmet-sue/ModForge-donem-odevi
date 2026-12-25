using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Files.Domain;
using ModForge.Modules.Files.Infrastructure;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Security;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Files.Application;

public sealed record InitUploadRequest(Guid ModId, string FileName, string ContentType, long ExpectedSizeBytes, int TotalChunks);
public sealed record InitUploadResponse(Guid UploadId, string StorageKey, int TotalChunks, DateTimeOffset ExpiresAtUtc);
public sealed record CompleteUploadResponse(Guid UploadId, string StorageKey, long SizeBytes, string Sha256Hex, FileScanStatus ScanStatus);
public sealed record DownloadLinkResponse(string DownloadUrl, DateTimeOffset ExpiresAtUtc, string FileName, long FileSizeBytes, string Sha256Hex);
public sealed record OpenedDownloadDto(Stream Stream, string FileName, string ContentType, string Sha256Hex);
public sealed record ArchiveEntryDto(string Path, long SizeBytes, long CompressedSizeBytes, bool IsDirectory);
public sealed record ArchivePreviewResponse(Guid FileId, string FileName, string Format, int TotalEntries, bool IsTruncated, IReadOnlyList<ArchiveEntryDto> Entries);

public interface IFileService
{
    Task<Result<InitUploadResponse>> InitUploadAsync(Guid userId, InitUploadRequest request, CancellationToken cancellationToken = default);
    Task<Result> UploadChunkAsync(Guid uploadId, int chunkIndex, Stream content, Guid userId, CancellationToken cancellationToken = default);
    Task<Result<CompleteUploadResponse>> CompleteUploadAsync(Guid uploadId, Guid userId, CancellationToken cancellationToken = default);
    Task<Result<DownloadLinkResponse>> CreateDownloadLinkAsync(Guid modFileId, Guid? userId, string source, string clientKey, bool isAdmin = false, CancellationToken cancellationToken = default);
    Task<Result<OpenedDownloadDto>> OpenSignedDownloadAsync(Guid modFileId, long expiresUnix, string signature, CancellationToken cancellationToken = default);
    Task<Result<ArchivePreviewResponse>> PreviewArchiveAsync(Guid modFileId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<FileScanLog>>> GetScanLogsAsync(Guid modFileId, CancellationToken cancellationToken = default);
}

public sealed class FileService(
    FilesDbContext dbContext,
    IModLookupService modLookup,
    IModEntitlementChecker entitlementChecker,
    IObjectStorageService storage,
    IVirusScanner virusScanner,
    IHmacSigner signer,
    IOptions<StorageOptions> storageOptions,
    IOptions<SecurityOptions> securityOptions,
    IClock clock,
    ILocalizer localizer,
    ILogger<FileService> logger,
    IActivityAuditService? activityAudit = null) : IFileService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    private const int MaxPreviewEntries = 500;
    private const long MaxNonSeekablePreviewBytes = 100L * 1024 * 1024;
    private const string ZipExtension = ".zip";

    public async Task<Result<InitUploadResponse>> InitUploadAsync(
        Guid userId,
        InitUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ext = Path.GetExtension(request.FileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(ext) || !securityOptions.Value.AllowedUploadExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Failure<InitUploadResponse>(Error.Validation("file.extension_not_allowed", localizer.Get("file.extension_not_allowed")));
        }

        if (request.ExpectedSizeBytes <= 0 || request.ExpectedSizeBytes > storageOptions.Value.MaxFileSizeBytes)
        {
            return Result.Failure<InitUploadResponse>(Error.Validation("file.too_large", localizer.Get("file.too_large")));
        }

        var canUpload = await modLookup.IsAuthorOrCoAuthorAsync(request.ModId, userId, "upload", cancellationToken);
        if (!canUpload)
        {
            return Result.Failure<InitUploadResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var safeFileName = Path.GetFileName(request.FileName);
        var session = new UploadSession
        {
            UserId = userId,
            ModId = request.ModId,
            FileName = safeFileName,
            ContentType = string.IsNullOrWhiteSpace(request.ContentType) ? "application/octet-stream" : request.ContentType,
            ExpectedSizeBytes = request.ExpectedSizeBytes,
            TotalChunks = Math.Max(1, request.TotalChunks),
            StorageKey = $"mods/{request.ModId:N}/{Guid.NewGuid():N}_{safeFileName}",
            ExpiresAtUtc = clock.UtcNow.AddHours(2)
        };

        dbContext.UploadSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(new InitUploadResponse(session.Id, session.StorageKey, session.TotalChunks, session.ExpiresAtUtc));
    }

    public async Task<Result> UploadChunkAsync(
        Guid uploadId,
        int chunkIndex,
        Stream content,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var session = await dbContext.UploadSessions.FirstOrDefaultAsync(x => x.Id == uploadId && x.UserId == userId, cancellationToken);
        if (session is null || session.IsCompleted)
        {
            return Result.Failure(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        var chunkKey = $"_chunks/{uploadId:N}/{chunkIndex:D6}.part";
        await storage.SaveAsync(chunkKey, content, "application/octet-stream", cancellationToken);
        session.ReceivedChunks = Math.Max(session.ReceivedChunks, chunkIndex + 1);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<CompleteUploadResponse>> CompleteUploadAsync(
        Guid uploadId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var session = await dbContext.UploadSessions.FirstOrDefaultAsync(x => x.Id == uploadId && x.UserId == userId, cancellationToken);
        if (session is null)
        {
            return Result.Failure<CompleteUploadResponse>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        await using var merged = new MemoryStream();
        for (var i = 0; i < session.TotalChunks; i++)
        {
            var chunkKey = $"_chunks/{uploadId:N}/{i:D6}.part";
            await using var part = await storage.OpenReadAsync(chunkKey, cancellationToken);
            if (part is null)
            {
                return Result.Failure<CompleteUploadResponse>(Error.Validation("file.missing_chunk", $"Missing chunk {i}."));
            }

            await part.CopyToAsync(merged, cancellationToken);
        }

        merged.Position = 0;
        var metadata = await storage.SaveAsync(session.StorageKey, merged, session.ContentType, cancellationToken);

        for (var i = 0; i < session.TotalChunks; i++)
        {
            await storage.DeleteAsync($"_chunks/{uploadId:N}/{i:D6}.part", cancellationToken);
        }

        merged.Position = 0;
        var scanResult = await virusScanner.ScanAsync(merged, session.FileName, metadata.Sha256Hex, cancellationToken);

        session.ComputedSha256Hex = metadata.Sha256Hex;
        session.IsCompleted = true;
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Upload {UploadId} completed ({Size} bytes, scan: {ScanStatus}).",
            uploadId, metadata.SizeBytes, scanResult.Status);

        return Result.Success(new CompleteUploadResponse(
            session.Id,
            metadata.StorageKey,
            metadata.SizeBytes,
            metadata.Sha256Hex,
            scanResult.Status));
    }

    public async Task<Result<DownloadLinkResponse>> CreateDownloadLinkAsync(
        Guid modFileId,
        Guid? userId,
        string source,
        string clientKey,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var file = await modLookup.GetFileByIdAsync(modFileId, cancellationToken);
        if (file is null || !file.IsActive)
        {
            return Result.Failure<DownloadLinkResponse>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        var mod = await modLookup.GetByIdAsync(file.ModId, cancellationToken);
        if (mod is not null && mod.IsPaid)
        {
            if (userId is null)
            {
                return Result.Failure<DownloadLinkResponse>(Error.Unauthorized("auth.required", "Authentication is required to download paid mods."));
            }

            if (!isAdmin)
            {
                var isAuthor = await modLookup.IsAuthorOrCoAuthorAsync(mod.Id, userId.Value, cancellationToken: cancellationToken);
                if (!isAuthor)
                {
                    var hasAccess = await entitlementChecker.HasModAccessAsync(userId.Value, mod.Id, cancellationToken);
                    if (!hasAccess)
                    {
                        return Result.Failure<DownloadLinkResponse>(Error.Forbidden("monetization.purchase_required", localizer.Get("monetization.purchase_required")));
                    }
                }
            }
        }

        if (file.ScanStatus == FileScanStatus.Infected)
        {
            return Result.Failure<DownloadLinkResponse>(Error.Forbidden("file.infected", localizer.Get("file.infected")));
        }

        if (file.ScanStatus != FileScanStatus.Clean)
        {
            return Result.Failure<DownloadLinkResponse>(Error.Validation("file.not_ready", localizer.Get("file.not_ready")));
        }

        var fingerprintHash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{userId?.ToString() ?? "anon"}:{clientKey}")));

        var alreadyDownloaded = await dbContext.DownloadRecords
            .AnyAsync(r => r.ModFileId == modFileId && r.ClientFingerprintHash == fingerprintHash, cancellationToken);

        dbContext.DownloadRecords.Add(new DownloadRecord
        {
            ModId = file.ModId,
            ModFileId = file.Id,
            UserId = userId,
            ClientFingerprintHash = fingerprintHash,
            IsUnique = !alreadyDownloaded,
            Source = source
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        await modLookup.IncrementDownloadCountAsync(file.ModId, file.Id, !alreadyDownloaded, cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Download,
            "mod.downloaded",
            ActorUserId: userId,
            TargetType: "ModFile",
            TargetId: file.Id.ToString(),
            TargetTitle: mod is not null ? $"{mod.Title} ({file.Version})" : file.FileName,
            Summary: $"Downloaded '{file.FileName}' v{file.Version} via '{source}' (Unique={!alreadyDownloaded})."), cancellationToken);

        var expiry = TimeSpan.FromMinutes(Math.Max(1, storageOptions.Value.SignedUrlExpiryMinutes));
        var expiresAt = clock.UtcNow.Add(expiry);
        var presigned = await storage.TryCreatePresignedDownloadUrlAsync(file.StorageKey, file.FileName, expiry, cancellationToken);
        if (!string.IsNullOrWhiteSpace(presigned))
        {
            return Result.Success(new DownloadLinkResponse(presigned, expiresAt, file.FileName, file.FileSizeBytes, file.Sha256Hex));
        }

        var expiresUnix = expiresAt.ToUnixTimeSeconds();
        var signature = signer.Sign($"{file.Id:N}:{expiresUnix}");
        var url = $"/api/v1/files/{file.Id}/content?expires={expiresUnix}&sig={signature}";
        return Result.Success(new DownloadLinkResponse(url, expiresAt, file.FileName, file.FileSizeBytes, file.Sha256Hex));
    }

    public async Task<Result<OpenedDownloadDto>> OpenSignedDownloadAsync(
        Guid modFileId,
        long expiresUnix,
        string signature,
        CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.FromUnixTimeSeconds(expiresUnix) <= clock.UtcNow)
        {
            return Result.Failure<OpenedDownloadDto>(Error.Unauthorized("auth.invalid_token", localizer.Get("auth.invalid_token")));
        }

        if (!signer.Verify($"{modFileId:N}:{expiresUnix}", signature))
        {
            return Result.Failure<OpenedDownloadDto>(Error.Forbidden("file.invalid_signature", "Invalid download signature."));
        }

        var file = await modLookup.GetFileByIdAsync(modFileId, cancellationToken);
        if (file is null || !file.IsActive || file.ScanStatus != FileScanStatus.Clean)
        {
            return Result.Failure<OpenedDownloadDto>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        if (stream is null)
        {
            return Result.Failure<OpenedDownloadDto>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        return Result.Success(new OpenedDownloadDto(stream, file.FileName, "application/octet-stream", file.Sha256Hex));
    }

    public async Task<Result<ArchivePreviewResponse>> PreviewArchiveAsync(
        Guid modFileId,
        CancellationToken cancellationToken = default)
    {
        var file = await modLookup.GetFileByIdAsync(modFileId, cancellationToken);
        if (file is null || !file.IsActive)
        {
            return Result.Failure<ArchivePreviewResponse>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        if (file.ScanStatus == FileScanStatus.Infected)
        {
            return Result.Failure<ArchivePreviewResponse>(Error.Forbidden("file.infected", localizer.Get("file.infected")));
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ZipExtension, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<ArchivePreviewResponse>(Error.Validation("file.preview_unsupported", "Only .zip archives can be previewed."));
        }

        await using var rawStream = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        if (rawStream is null)
        {
            return Result.Failure<ArchivePreviewResponse>(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        Stream seekable = rawStream;
        MemoryStream? buffered = null;
        try
        {
            if (!rawStream.CanSeek)
            {
                buffered = new MemoryStream();
                var copiedWithinLimit = await CopyBoundedAsync(rawStream, buffered, MaxNonSeekablePreviewBytes, cancellationToken);
                if (!copiedWithinLimit)
                {
                    return Result.Failure<ArchivePreviewResponse>(Error.Validation("file.preview_too_large", "Archive is too large to preview."));
                }

                buffered.Position = 0;
                seekable = buffered;
            }

            // Read only central directory metadata to avoid decompressing untrusted entries (zip-bomb protection).
            using var archive = new ZipArchive(seekable, ZipArchiveMode.Read, leaveOpen: false);
            var totalEntries = archive.Entries.Count;
            var entries = archive.Entries
                .Select(entry =>
                {
                    var normalizedPath = entry.FullName.Replace('\\', '/');
                    var isDirectory = normalizedPath.EndsWith('/');
                    return new ArchiveEntryDto(normalizedPath, entry.Length, entry.CompressedLength, isDirectory);
                })
                .OrderByDescending(e => e.IsDirectory)
                .ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
                .Take(MaxPreviewEntries)
                .ToList();

            return Result.Success(new ArchivePreviewResponse(
                file.Id,
                file.FileName,
                "zip",
                totalEntries,
                totalEntries > MaxPreviewEntries,
                entries));
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "Invalid zip archive encountered while previewing file {ModFileId}.", modFileId);
            return Result.Failure<ArchivePreviewResponse>(Error.Validation("file.invalid_archive", "The archive file is invalid or corrupted."));
        }
        finally
        {
            if (buffered is not null)
            {
                await buffered.DisposeAsync();
            }
        }
    }

    private static async Task<bool> CopyBoundedAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long totalRead = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(buffer, cancellationToken);
            if (bytesRead == 0)
            {
                return true;
            }

            totalRead += bytesRead;
            if (totalRead > maxBytes)
            {
                return false;
            }

            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }
    }

    public async Task<Result<IReadOnlyList<FileScanLog>>> GetScanLogsAsync(Guid modFileId, CancellationToken cancellationToken = default)
    {
        var logs = await dbContext.FileScanLogs.AsNoTracking()
            .Where(l => l.ModFileId == modFileId)
            .OrderByDescending(l => l.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<FileScanLog>>(logs);
    }
}

public sealed class ModFileScanEventHandler(
    FilesDbContext dbContext,
    IModLookupService modLookup,
    IObjectStorageService storage,
    IVirusScanner virusScanner,
    ILogger<ModFileScanEventHandler> logger) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => ModFileRegisteredIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<ModFileRegisteredIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is null) return;

        await modLookup.UpdateFileScanStatusAsync(evt.ModFileId, FileScanStatus.Scanning, null, 0, null, cancellationToken);

        VirusScanResult scanResult;
        await using var stream = await storage.OpenReadAsync(evt.StorageKey, cancellationToken);
        if (stream is null)
        {
            scanResult = new VirusScanResult(FileScanStatus.Failed, "System", "Storage object not found.");
        }
        else
        {
            scanResult = await virusScanner.ScanAsync(stream, evt.FileName, evt.Sha256Hex, cancellationToken);
        }

        dbContext.FileScanLogs.Add(new FileScanLog
        {
            ModFileId = evt.ModFileId,
            Status = scanResult.Status,
            Engine = scanResult.Engine,
            Detail = scanResult.Detail
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        await modLookup.UpdateFileScanStatusAsync(evt.ModFileId, scanResult.Status, null, 0, null, cancellationToken);
        if (scanResult.Status == FileScanStatus.Infected)
        {
            await modLookup.SetModQuarantineAsync(evt.ModId, true, scanResult.Detail, cancellationToken);
            logger.LogWarning("Quarantined mod {ModId} after infected file {FileId}.", evt.ModId, evt.ModFileId);
        }
    }
}

public sealed class DownloadHistoryLookup(FilesDbContext dbContext) : IDownloadHistoryLookup
{
    public Task<bool> HasUserDownloadedModAsync(Guid userId, Guid modId, CancellationToken cancellationToken = default) =>
        dbContext.DownloadRecords.AsNoTracking().AnyAsync(r => r.UserId == userId && r.ModId == modId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetUsersWhoDownloadedModAsync(
        Guid modId,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var distinctIds = userIds.Distinct().ToArray();
        var downloadedUserIds = await dbContext.DownloadRecords.AsNoTracking()
            .Where(r => r.ModId == modId && r.UserId != null && distinctIds.Contains(r.UserId.Value))
            .Select(r => r.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        return downloadedUserIds.ToHashSet();
    }

    public async Task<IReadOnlyList<DailyDownloadStatDto>> GetDailyStatsForModAsync(
        Guid modId,
        int days,
        CancellationToken cancellationToken = default)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
        var rows = await dbContext.DownloadRecords.AsNoTracking()
            .Where(r => r.ModId == modId && r.CreatedAtUtc >= since)
            .Select(r => new { r.CreatedAtUtc, r.IsUnique })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => DateOnly.FromDateTime(r.CreatedAtUtc.UtcDateTime))
            .OrderBy(g => g.Key)
            .Select(g => new DailyDownloadStatDto(g.Key, g.LongCount(), g.LongCount(x => x.IsUnique)))
            .ToList();
    }
}

public sealed class FileDeliveryService(IFileService fileService) : IFileDeliveryService
{
    public async Task<DownloadLinkDto?> CreateSignedDownloadLinkAsync(Guid modFileId, Guid? userId, CancellationToken cancellationToken = default)
    {
        var result = await fileService.CreateDownloadLinkAsync(modFileId, userId, "nxm", userId?.ToString() ?? "nxm-client", false, cancellationToken);
        return result.IsSuccess
            ? new DownloadLinkDto(result.Value.DownloadUrl, result.Value.ExpiresAtUtc, result.Value.FileName, result.Value.FileSizeBytes, result.Value.Sha256Hex)
            : null;
    }
}
