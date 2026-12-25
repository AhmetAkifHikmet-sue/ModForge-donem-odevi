using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Games.Contracts;

public sealed record GameLookupDto(
    Guid Id,
    string Slug,
    string Name,
    string? CoverImageUrl,
    bool IsActive);

public sealed record GameCategoryLookupDto(Guid Id, Guid GameId, string Slug, string NameTr, string NameEn);

public interface IGameLookupService
{
    Task<GameLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<GameLookupDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, GameLookupDto>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);
    Task<GameCategoryLookupDto?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, GameCategoryLookupDto>> GetCategoriesByIdsAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken = default);
}

public sealed record GameUpdatedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid GameId,
    string GameSlug,
    string GameName,
    bool IsDeleted) : IIntegrationEvent
{
    public const string TypeName = "games.game.updated.v1";
    public string EventType => TypeName;
}
