using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Games.Domain;

public sealed class Game : Entity
{
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? CoverImageUrl { get; set; }
    public string? BannerImageUrl { get; set; }
    public string? Genre { get; set; }
    public string? Developer { get; set; }
    public int? ReleaseYear { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }
    public int SortOrder { get; set; }
    public ICollection<GameCategory> Categories { get; set; } = [];
    public ICollection<GameVersion> Versions { get; set; } = [];
    public ICollection<GameTag> Tags { get; set; } = [];
}

public sealed class GameCategory : Entity
{
    public Guid GameId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string NameTr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

public sealed class GameVersion : Entity
{
    public Guid GameId { get; set; }
    public string VersionLabel { get; set; } = string.Empty;
    public bool IsLatest { get; set; }
    public DateTimeOffset? ReleasedAtUtc { get; set; }
}

public sealed class GameTag : Entity
{
    public Guid GameId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string LabelTr { get; set; } = string.Empty;
    public string LabelEn { get; set; } = string.Empty;
}
