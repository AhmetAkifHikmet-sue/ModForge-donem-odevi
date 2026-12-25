namespace ModForge.Modules.Files.Contracts;

public sealed record DownloadLinkDto(string Url, DateTimeOffset ExpiresAtUtc, string FileName, long FileSizeBytes, string Sha256Hex);

public interface IDownloadHistoryLookup
{
    Task<bool> HasUserDownloadedModAsync(Guid userId, Guid modId, CancellationToken cancellationToken = default);
    Task<IReadOnlySet<Guid>> GetUsersWhoDownloadedModAsync(Guid modId, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DailyDownloadStatDto>> GetDailyStatsForModAsync(Guid modId, int days, CancellationToken cancellationToken = default);
}

public sealed record DailyDownloadStatDto(DateOnly Date, long TotalDownloads, long UniqueDownloads);

public interface IFileDeliveryService
{
    Task<DownloadLinkDto?> CreateSignedDownloadLinkAsync(Guid modFileId, Guid? userId, CancellationToken cancellationToken = default);
}
