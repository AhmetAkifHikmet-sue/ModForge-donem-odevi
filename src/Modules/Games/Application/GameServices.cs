using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Games.Contracts;
using ModForge.Modules.Games.Domain;
using ModForge.Modules.Games.Infrastructure;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;

namespace ModForge.Modules.Games.Application;

public sealed record GameSummaryResponse(
    Guid Id,
    string Slug,
    string Name,
    string Description,
    string? CoverImageUrl,
    string? Genre,
    int? ReleaseYear,
    int CategoryCount,
    int VersionCount);

public sealed record GameCategoryResponse(Guid Id, string Slug, string NameTr, string NameEn, string? Description, int SortOrder);
public sealed record GameVersionResponse(Guid Id, string VersionLabel, bool IsLatest, DateTimeOffset? ReleasedAtUtc);
public sealed record GameTagResponse(Guid Id, string Slug, string LabelTr, string LabelEn);

public sealed record GameDetailResponse(
    Guid Id,
    string Slug,
    string Name,
    string Description,
    string? CoverImageUrl,
    string? BannerImageUrl,
    string? Genre,
    string? Developer,
    int? ReleaseYear,
    IReadOnlyList<GameCategoryResponse> Categories,
    IReadOnlyList<GameVersionResponse> Versions,
    IReadOnlyList<GameTagResponse> Tags);

public sealed record CreateGameRequest(
    string Name,
    string? Slug,
    string Description,
    string? CoverImageUrl,
    string? BannerImageUrl,
    string? Genre,
    string? Developer,
    int? ReleaseYear);

public sealed record CreateCategoryRequest(string NameTr, string NameEn, string? Slug, string? Description, int SortOrder = 0);
public sealed record CreateGameVersionRequest(string VersionLabel, bool IsLatest, DateTimeOffset? ReleasedAtUtc);
public sealed record CreateGameTagRequest(string LabelTr, string LabelEn, string? Slug);
public sealed record UpdateGameRequest(
    string Name,
    string Description,
    string? Genre,
    string? Developer,
    int? ReleaseYear,
    string? CoverImageUrl,
    string? BannerImageUrl,
    bool IsActive = true);

public sealed record AdminGameResponse(
    Guid Id,
    string Slug,
    string Name,
    string Description,
    string? CoverImageUrl,
    string? BannerImageUrl,
    string? Genre,
    string? Developer,
    int? ReleaseYear,
    bool IsActive,
    bool IsDeleted,
    int CategoryCount,
    int VersionCount,
    DateTimeOffset UpdatedAtUtc);

public interface IGameService
{
    Task<Result<PagedResponse<GameSummaryResponse>>> ListAsync(PagedRequest paging, string? query, CancellationToken cancellationToken = default);
    Task<Result<GameDetailResponse>> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<Result<GameDetailResponse>> CreateAsync(CreateGameRequest request, CancellationToken cancellationToken = default);
    Task<Result<GameCategoryResponse>> AddCategoryAsync(string gameSlug, CreateCategoryRequest request, CancellationToken cancellationToken = default);
    Task<Result<GameVersionResponse>> AddVersionAsync(string gameSlug, CreateGameVersionRequest request, CancellationToken cancellationToken = default);
    Task<Result<GameTagResponse>> AddTagAsync(string gameSlug, CreateGameTagRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<AdminGameResponse>>> AdminListAsync(string? query, bool includeDeleted, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<AdminGameResponse>> AdminUpdateAsync(Guid gameId, UpdateGameRequest request, CancellationToken cancellationToken = default);
    Task<Result> AdminDeleteAsync(Guid gameId, CancellationToken cancellationToken = default);
}

public sealed class GameService(
    GamesDbContext dbContext,
    IOutboxWriter outboxWriter,
    IClock clock,
    ILocalizer localizer,
    IActivityAuditService? activityAudit = null) : IGameService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    public async Task<Result<PagedResponse<GameSummaryResponse>>> ListAsync(
        PagedRequest paging,
        string? query,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = dbContext.Games.AsNoTracking().Where(g => g.IsActive);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(g => g.Name.ToLower().Contains(term) || g.Slug.ToLower().Contains(term));
        }

        var total = await baseQuery.LongCountAsync(cancellationToken);
        var items = await baseQuery
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Name)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(g => new GameSummaryResponse(
                g.Id,
                g.Slug,
                g.Name,
                g.Description,
                g.CoverImageUrl,
                g.Genre,
                g.ReleaseYear,
                g.Categories.Count,
                g.Versions.Count))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<GameSummaryResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<GameDetailResponse>> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        var game = await dbContext.Games
            .AsNoTracking()
            .Where(g => g.Slug == normalized && g.IsActive)
            .Select(g => new GameDetailResponse(
                g.Id,
                g.Slug,
                g.Name,
                g.Description,
                g.CoverImageUrl,
                g.BannerImageUrl,
                g.Genre,
                g.Developer,
                g.ReleaseYear,
                g.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.NameEn)
                    .Select(c => new GameCategoryResponse(c.Id, c.Slug, c.NameTr, c.NameEn, c.Description, c.SortOrder)).ToList(),
                g.Versions.OrderByDescending(v => v.IsLatest).ThenByDescending(v => v.ReleasedAtUtc)
                    .Select(v => new GameVersionResponse(v.Id, v.VersionLabel, v.IsLatest, v.ReleasedAtUtc)).ToList(),
                g.Tags.OrderBy(t => t.LabelEn)
                    .Select(t => new GameTagResponse(t.Id, t.Slug, t.LabelTr, t.LabelEn)).ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        return game is null
            ? Result.Failure<GameDetailResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")))
            : Result.Success(game);
    }

    public async Task<Result<GameDetailResponse>> CreateAsync(CreateGameRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<GameDetailResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var slug = SlugGenerator.Generate(string.IsNullOrWhiteSpace(request.Slug) ? request.Name : request.Slug);
        var exists = await dbContext.Games.AnyAsync(g => g.Slug == slug, cancellationToken);
        if (exists)
        {
            return Result.Failure<GameDetailResponse>(Error.Conflict("game.slug_exists", localizer.Get("game.slug_exists")));
        }

        var game = new Game
        {
            Slug = slug,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            CoverImageUrl = request.CoverImageUrl?.Trim(),
            BannerImageUrl = request.BannerImageUrl?.Trim(),
            Genre = request.Genre?.Trim(),
            Developer = request.Developer?.Trim(),
            ReleaseYear = request.ReleaseYear,
            IsActive = true
        };

        dbContext.Games.Add(game);
        await dbContext.SaveChangesAsync(cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "game.created",
            TargetType: "Game",
            TargetId: game.Id.ToString(),
            TargetTitle: game.Name,
            Summary: $"Created game '{game.Name}' (slug: '{game.Slug}', releaseYear: {game.ReleaseYear?.ToString() ?? "N/A"})."), cancellationToken);

        return Result.Success(new GameDetailResponse(
            game.Id, game.Slug, game.Name, game.Description, game.CoverImageUrl, game.BannerImageUrl,
            game.Genre, game.Developer, game.ReleaseYear, [], [], []));
    }

    public async Task<Result<GameCategoryResponse>> AddCategoryAsync(
        string gameSlug,
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var game = await dbContext.Games.FirstOrDefaultAsync(g => g.Slug == gameSlug.ToLowerInvariant(), cancellationToken);
        if (game is null)
        {
            return Result.Failure<GameCategoryResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var slug = SlugGenerator.Generate(string.IsNullOrWhiteSpace(request.Slug) ? request.NameEn : request.Slug);
        var category = new GameCategory
        {
            GameId = game.Id,
            Slug = slug,
            NameTr = request.NameTr.Trim(),
            NameEn = request.NameEn.Trim(),
            Description = request.Description?.Trim(),
            SortOrder = request.SortOrder
        };

        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new GameCategoryResponse(category.Id, category.Slug, category.NameTr, category.NameEn, category.Description, category.SortOrder));
    }

    public async Task<Result<GameVersionResponse>> AddVersionAsync(
        string gameSlug,
        CreateGameVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        var game = await dbContext.Games.FirstOrDefaultAsync(g => g.Slug == gameSlug.ToLowerInvariant(), cancellationToken);
        if (game is null)
        {
            return Result.Failure<GameVersionResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        if (request.IsLatest)
        {
            var previousLatest = await dbContext.Versions
                .Where(v => v.GameId == game.Id && v.IsLatest)
                .ToListAsync(cancellationToken);
            foreach (var item in previousLatest)
            {
                item.IsLatest = false;
            }
        }

        var version = new GameVersion
        {
            GameId = game.Id,
            VersionLabel = request.VersionLabel.Trim(),
            IsLatest = request.IsLatest,
            ReleasedAtUtc = request.ReleasedAtUtc
        };

        dbContext.Versions.Add(version);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new GameVersionResponse(version.Id, version.VersionLabel, version.IsLatest, version.ReleasedAtUtc));
    }

    public async Task<Result<GameTagResponse>> AddTagAsync(
        string gameSlug,
        CreateGameTagRequest request,
        CancellationToken cancellationToken = default)
    {
        var game = await dbContext.Games.FirstOrDefaultAsync(g => g.Slug == gameSlug.ToLowerInvariant(), cancellationToken);
        if (game is null)
        {
            return Result.Failure<GameTagResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var slug = SlugGenerator.Generate(string.IsNullOrWhiteSpace(request.Slug) ? request.LabelEn : request.Slug);
        var tag = new GameTag
        {
            GameId = game.Id,
            Slug = slug,
            LabelTr = request.LabelTr.Trim(),
            LabelEn = request.LabelEn.Trim()
        };

        dbContext.Tags.Add(tag);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new GameTagResponse(tag.Id, tag.Slug, tag.LabelTr, tag.LabelEn));
    }

    public async Task<Result<PagedResponse<AdminGameResponse>>> AdminListAsync(
        string? query,
        bool includeDeleted,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = includeDeleted
            ? dbContext.Games.IgnoreQueryFilters().AsNoTracking()
            : dbContext.Games.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(g => g.Name.ToLower().Contains(term) || g.Slug.ToLower().Contains(term));
        }

        var total = await baseQuery.LongCountAsync(cancellationToken);
        var items = await baseQuery
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Name)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(g => new AdminGameResponse(
                g.Id,
                g.Slug,
                g.Name,
                g.Description,
                g.CoverImageUrl,
                g.BannerImageUrl,
                g.Genre,
                g.Developer,
                g.ReleaseYear,
                g.IsActive,
                g.IsDeleted,
                g.Categories.Count,
                g.Versions.Count,
                g.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<AdminGameResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<AdminGameResponse>> AdminUpdateAsync(
        Guid gameId,
        UpdateGameRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Result.Failure<AdminGameResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var game = await dbContext.Games
            .Include(g => g.Categories)
            .Include(g => g.Versions)
            .FirstOrDefaultAsync(g => g.Id == gameId, cancellationToken);
        if (game is null)
        {
            return Result.Failure<AdminGameResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var prevName = game.Name;
        var prevActive = game.IsActive;
        game.Name = request.Name.Trim();
        game.Description = request.Description?.Trim() ?? string.Empty;
        game.Genre = request.Genre?.Trim();
        game.Developer = request.Developer?.Trim();
        game.ReleaseYear = request.ReleaseYear;
        game.CoverImageUrl = request.CoverImageUrl?.Trim();
        game.BannerImageUrl = request.BannerImageUrl?.Trim();
        game.IsActive = request.IsActive;
        game.Touch(clock.UtcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new GameUpdatedIntegrationEvent(Guid.NewGuid(), clock.UtcNow, game.Id, game.Slug, game.Name, false),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "game.updated",
            TargetType: "Game",
            TargetId: game.Id.ToString(),
            TargetTitle: game.Name,
            Summary: $"Updated game '{game.Slug}': Name '{prevName}' -> '{game.Name}', IsActive {prevActive} -> {game.IsActive}."), cancellationToken);

        return Result.Success(new AdminGameResponse(
            game.Id, game.Slug, game.Name, game.Description, game.CoverImageUrl, game.BannerImageUrl,
            game.Genre, game.Developer, game.ReleaseYear, game.IsActive, game.IsDeleted,
            game.Categories.Count, game.Versions.Count, game.UpdatedAtUtc));
    }

    public async Task<Result> AdminDeleteAsync(Guid gameId, CancellationToken cancellationToken = default)
    {
        var game = await dbContext.Games.FirstOrDefaultAsync(g => g.Id == gameId, cancellationToken);
        if (game is null)
        {
            return Result.Failure(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var now = clock.UtcNow;
        game.IsDeleted = true;
        game.IsActive = false;
        game.DeletedAtUtc = now;
        game.Touch(now);

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new GameUpdatedIntegrationEvent(Guid.NewGuid(), now, game.Id, game.Slug, game.Name, true),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "game.deleted",
            TargetType: "Game",
            TargetId: game.Id.ToString(),
            TargetTitle: game.Name,
            Summary: $"Soft-deleted game '{game.Name}' (slug: '{game.Slug}')."), cancellationToken);

        return Result.Success();
    }
}

public sealed class GameLookupService(GamesDbContext dbContext) : IGameLookupService
{
    public async Task<GameLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        await dbContext.Games.AsNoTracking()
            .Where(g => g.Slug == slug.ToLowerInvariant())
            .Select(g => new GameLookupDto(g.Id, g.Slug, g.Name, g.CoverImageUrl, g.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<GameLookupDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await dbContext.Games.AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => new GameLookupDto(g.Id, g.Slug, g.Name, g.CoverImageUrl, g.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, GameLookupDto>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0) return new Dictionary<Guid, GameLookupDto>();
        return await dbContext.Games.AsNoTracking()
            .Where(g => ids.Contains(g.Id))
            .Select(g => new GameLookupDto(g.Id, g.Slug, g.Name, g.CoverImageUrl, g.IsActive))
            .ToDictionaryAsync(g => g.Id, cancellationToken);
    }

    public async Task<GameCategoryLookupDto?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default) =>
        await dbContext.Categories.AsNoTracking()
            .Where(c => c.Id == categoryId)
            .Select(c => new GameCategoryLookupDto(c.Id, c.GameId, c.Slug, c.NameTr, c.NameEn))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, GameCategoryLookupDto>> GetCategoriesByIdsAsync(
        IReadOnlyCollection<Guid> categoryIds,
        CancellationToken cancellationToken = default)
    {
        if (categoryIds.Count == 0) return new Dictionary<Guid, GameCategoryLookupDto>();
        return await dbContext.Categories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .Select(c => new GameCategoryLookupDto(c.Id, c.GameId, c.Slug, c.NameTr, c.NameEn))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
    }
}
