using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Mods.Domain;

public enum ModStatus
{
    Draft = 1,
    PendingApproval = 2,
    Published = 3,
    Hidden = 4,
    Quarantined = 5
}

public enum RedistributionPermission
{
    Allowed = 1,
    WithCredit = 2,
    AskAuthor = 3,
    Prohibited = 4
}

public sealed class Mod : Entity
{
    public Guid GameId { get; set; }
    public string GameSlug { get; set; } = string.Empty;
    public Guid CategoryId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string DescriptionMarkdown { get; set; } = string.Empty;
    public string? ChangelogMarkdown { get; set; }
    public string? InstallInstructions { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string PrimaryLanguage { get; set; } = SupportedLanguages.Turkish;
    public Guid PrimaryAuthorId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public string CurrentVersion { get; set; } = "1.0.0";
    public ModStatus Status { get; set; } = ModStatus.Draft;
    public bool IsAdultContent { get; set; }
    public bool IsPaid { get; set; }
    public long PriceCents { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public bool AllowComments { get; set; } = true;
    public bool AllowBugReports { get; set; } = true;
    public RedistributionPermission RedistributionPolicy { get; set; } = RedistributionPermission.WithCredit;
    public string? PermissionsNote { get; set; }
    public string? QuarantineReason { get; set; }
    public long TotalDownloads { get; set; }
    public long UniqueDownloads { get; set; }
    public long EndorsementCount { get; set; }
    public long ViewCount { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }

    public ICollection<ModAuthor> Authors { get; set; } = [];
    public ICollection<ModFile> Files { get; set; } = [];
    public ICollection<ModDependency> Dependencies { get; set; } = [];
    public ICollection<ModConflict> Conflicts { get; set; } = [];
    public ICollection<ModMedia> MediaItems { get; set; } = [];
    public ICollection<ModTag> Tags { get; set; } = [];
    public ICollection<ModGameVersion> CompatibleVersions { get; set; } = [];
    public ICollection<ModTranslation> Translations { get; set; } = [];
}

public sealed class ModAuthor : Entity
{
    public Guid ModId { get; set; }
    public Guid UserId { get; set; }
    public bool IsPrimaryOwner { get; set; }
    public bool CanEditPage { get; set; } = true;
    public bool CanUploadFiles { get; set; } = true;
    public bool CanManageBugs { get; set; } = true;
    public bool CanViewStats { get; set; } = true;
}

public sealed class ModFile : Entity
{
    public Guid ModId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public ModFileCategory Category { get; set; } = ModFileCategory.Main;
    public string? Description { get; set; }
    public string? Changelog { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string Sha256Hex { get; set; } = string.Empty;
    public FileScanStatus ScanStatus { get; set; } = FileScanStatus.Pending;
    public long DownloadCount { get; set; }
    public long UniqueDownloadCount { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }
}

public sealed class ModDependency : Entity
{
    public Guid ModId { get; set; }
    public Guid? RequiredModId { get; set; }
    public string? ExternalName { get; set; }
    public string? ExternalUrl { get; set; }
    public DependencyType Type { get; set; } = DependencyType.Required;
    public string? Notes { get; set; }
}

public sealed class ModConflict : Entity
{
    public Guid ModId { get; set; }
    public Guid? ConflictingModId { get; set; }
    public string? ExternalName { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public sealed class ModMedia : Entity
{
    public Guid ModId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public bool IsVideo { get; set; }
    public int SortOrder { get; set; }
}

public sealed class ModTag : Entity
{
    public Guid ModId { get; set; }
    public string Slug { get; set; } = string.Empty;
}

public sealed class ModGameVersion : Entity
{
    public Guid ModId { get; set; }
    public string VersionLabel { get; set; } = string.Empty;
}

public sealed class ModTranslation : Entity
{
    public Guid ModId { get; set; }
    public string Language { get; set; } = SupportedLanguages.English;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string DescriptionMarkdown { get; set; } = string.Empty;
}
