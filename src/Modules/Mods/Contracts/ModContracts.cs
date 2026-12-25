using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Mods.Contracts;

public sealed record ModLookupDto(
    Guid Id,
    Guid GameId,
    string GameSlug,
    string GameName,
    Guid CategoryId,
    string Slug,
    string Title,
    string Summary,
    Guid PrimaryAuthorId,
    string AuthorName,
    bool IsAdultContent,
    bool IsPublished,
    bool IsQuarantined,
    string? ThumbnailUrl,
    long TotalDownloads,
    long UniqueDownloads,
    long EndorsementCount,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> CompatibleGameVersions,
    bool IsPaid = false,
    long PriceCents = 0,
    double AverageRating = 0,
    int ReviewCount = 0,
    bool IsDeleted = false);

public sealed record ModDependencyLookupDto(
    Guid? RequiredModId,
    string? ExternalName,
    DependencyType Type,
    string? Notes);

public sealed record ModConflictLookupDto(
    Guid? ConflictingModId,
    string? ExternalName,
    string Reason);

public sealed record ModCompatibilityDto(
    Guid ModId,
    string Slug,
    string Title,
    string GameSlug,
    IReadOnlyList<string> CompatibleGameVersions,
    IReadOnlyList<ModDependencyLookupDto> Dependencies,
    IReadOnlyList<ModConflictLookupDto> Conflicts);

public interface IModEntitlementChecker
{
    Task<bool> HasModAccessAsync(Guid userId, Guid modId, CancellationToken cancellationToken = default);
}

public interface IModOwnershipLookup
{
    Task<IReadOnlyDictionary<Guid, int>> GetOwnedModCountsForModsAsync(
        IReadOnlyCollection<Guid> modIds,
        CancellationToken cancellationToken = default);
}

public sealed record ModFileLookupDto(
    Guid Id,
    Guid ModId,
    string FileName,
    string Version,
    ModFileCategory Category,
    string StorageKey,
    long FileSizeBytes,
    string Sha256Hex,
    FileScanStatus ScanStatus,
    bool IsActive);

public interface IModLookupService
{
    Task<ModLookupDto?> GetByIdAsync(Guid modId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, ModLookupDto>> GetByIdsAsync(IReadOnlyCollection<Guid> modIds, CancellationToken cancellationToken = default);
    Task<ModLookupDto?> GetBySlugAsync(string gameSlug, string modSlug, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ModLookupDto>> ListAllPublishedForIndexingAsync(CancellationToken cancellationToken = default);
    Task<ModFileLookupDto?> GetFileByIdAsync(Guid fileId, CancellationToken cancellationToken = default);
    Task<bool> IsAuthorOrCoAuthorAsync(Guid modId, Guid userId, string? requiredPermission = null, CancellationToken cancellationToken = default);
    Task IncrementDownloadCountAsync(Guid modId, Guid fileId, bool isUnique, CancellationToken cancellationToken = default);
    Task ApplyEndorsementDeltaAsync(Guid modId, int delta, CancellationToken cancellationToken = default);
    Task UpdateRatingSummaryAsync(Guid modId, double averageRating, int reviewCount, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetAuthorModIdsAsync(Guid authorUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ModCompatibilityDto>> GetCompatibilityDataAsync(IReadOnlyCollection<Guid> modIds, CancellationToken cancellationToken = default);
    Task UpdateFileScanStatusAsync(Guid fileId, FileScanStatus status, string? storageKey, long sizeBytes, string? sha256Hex, CancellationToken cancellationToken = default);
    Task SetModQuarantineAsync(Guid modId, bool isQuarantined, string? reason, CancellationToken cancellationToken = default);
    Task SetModPublishedAsync(Guid modId, bool isPublished, CancellationToken cancellationToken = default);
    Task AddOrUpdateCoAuthorAsync(Guid modId, Guid userId, bool canEditPage, bool canUploadFiles, bool canManageBugs, bool canViewStats, CancellationToken cancellationToken = default);
    Task RemoveCoAuthorAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default);
}

public sealed record ModPublishedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid ModId,
    Guid GameId,
    string GameSlug,
    string ModSlug,
    string Title,
    Guid AuthorId,
    bool IsAdultContent) : IIntegrationEvent
{
    public const string TypeName = "mods.mod.published.v1";
    public string EventType => TypeName;
}

public sealed record ModUpdatedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid ModId,
    string GameSlug,
    string ModSlug,
    string Title) : IIntegrationEvent
{
    public const string TypeName = "mods.mod.updated.v1";
    public string EventType => TypeName;
}

public sealed record ModRemovedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid ModId,
    string GameSlug,
    string ModSlug) : IIntegrationEvent
{
    public const string TypeName = "mods.mod.removed.v1";
    public string EventType => TypeName;
}

public sealed record ModFileRegisteredIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid ModId,
    Guid ModFileId,
    string FileName,
    string StorageKey,
    string Sha256Hex) : IIntegrationEvent
{
    public const string TypeName = "mods.file.registered.v1";
    public string EventType => TypeName;
}
