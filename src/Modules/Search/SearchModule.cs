using System.Text.Json;
using Meilisearch;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Modules.Games.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using AppResult = ModForge.SharedKernel.Results.Result;

namespace ModForge.Modules.Search;

public sealed class SearchModDocument
{
    public Guid Id { get; set; }
    public string GameSlug { get; set; } = string.Empty;
    public string GameName { get; set; } = string.Empty;
    public Guid CategoryId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public Guid? PrimaryAuthorId { get; set; }
    public string? ThumbnailUrl { get; set; }
    public bool IsAdultContent { get; set; }
    public bool IsPaid { get; set; }
    public long PriceCents { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public long UniqueDownloads { get; set; }
    public long EndorsementCount { get; set; }
    public double TrendScore { get; set; }
    public string TagsCsv { get; set; } = string.Empty;
    public string GameVersionsCsv { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class SearchDbContext(DbContextOptions<SearchDbContext> options) : DbContext(options)
{
    public DbSet<SearchModDocument> Documents => Set<SearchModDocument>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Search);
        modelBuilder.Entity<SearchModDocument>(e =>
        {
            e.ToTable("search_documents");
            e.HasKey(x => x.Id);
            e.Property(x => x.GameSlug).HasMaxLength(100).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(160).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(500).IsRequired();
            e.HasIndex(x => x.GameSlug);
            e.HasIndex(x => x.TrendScore);
        });
    }
}

public sealed record SearchModHit(
    Guid Id,
    string GameSlug,
    string GameName,
    Guid CategoryId,
    string Slug,
    string Title,
    string Summary,
    string AuthorName,
    string? ThumbnailUrl,
    bool IsAdultContent,
    long UniqueDownloads,
    long EndorsementCount,
    double TrendScore,
    IReadOnlyList<string> Tags,
    DateTimeOffset UpdatedAtUtc,
    bool IsPaid = false,
    long PriceCents = 0,
    double AverageRating = 0,
    int ReviewCount = 0,
    Guid? PrimaryAuthorId = null);

public sealed record SearchAutocompleteHit(
    Guid Id,
    string Slug,
    string GameSlug,
    string GameName,
    string Title,
    string? ThumbnailUrl,
    bool IsPaid,
    long PriceCents,
    Guid? PrimaryAuthorId = null);

public sealed record SearchModsRequest(
    string? Query = null,
    string? GameSlug = null,
    Guid? CategoryId = null,
    string? Tag = null,
    string? GameVersion = null,
    bool IncludeAdult = false,
    string SortBy = "trending",
    int Page = 1,
    int PageSize = 20,
    bool? IsPaid = null);

public interface ISearchService
{
    Task<ModForge.SharedKernel.Results.Result<PagedResponse<SearchModHit>>> SearchModsAsync(SearchModsRequest request, CancellationToken cancellationToken = default);
    Task<ModForge.SharedKernel.Results.Result<IReadOnlyList<string>>> SuggestAsync(string query, int limit = 8, CancellationToken cancellationToken = default);
    Task<ModForge.SharedKernel.Results.Result<IReadOnlyList<SearchAutocompleteHit>>> AutocompleteAsync(string query, int limit = 8, CancellationToken cancellationToken = default);
    Task<ModForge.SharedKernel.Results.Result<SearchModHit>> GetRandomModAsync(string? gameSlug = null, bool includeAdult = false, CancellationToken cancellationToken = default);
    Task IndexModAsync(Guid modId, CancellationToken cancellationToken = default);
    Task RemoveModAsync(Guid modId, CancellationToken cancellationToken = default);
    Task HandleGameUpdatedAsync(Guid gameId, string gameSlug, string gameName, bool isDeleted, CancellationToken cancellationToken = default);
    Task<int> ReindexAllAsync(CancellationToken cancellationToken = default);
}

public sealed class SearchService(
    SearchDbContext dbContext,
    IModLookupService modLookup,
    IOptions<SearchOptions> searchOptions,
    ILogger<SearchService> logger) : ISearchService
{
    public async Task<ModForge.SharedKernel.Results.Result<PagedResponse<SearchModHit>>> SearchModsAsync(
        SearchModsRequest request,
        CancellationToken cancellationToken = default)
    {
        var paging = new PagedRequest(request.Page, request.PageSize);

        if (UseMeilisearch())
        {
            var meiliResult = await TrySearchMeilisearchAsync(request, paging, cancellationToken);
            if (meiliResult is not null)
            {
                return AppResult.Success(meiliResult);
            }
        }

        var query = dbContext.Documents.AsNoTracking();

        if (!request.IncludeAdult)
        {
            query = query.Where(d => !d.IsAdultContent);
        }

        if (!string.IsNullOrWhiteSpace(request.GameSlug))
        {
            var gameSlug = request.GameSlug.Trim().ToLowerInvariant();
            query = query.Where(d => d.GameSlug == gameSlug);
        }

        if (request.CategoryId.HasValue)
        {
            query = query.Where(d => d.CategoryId == request.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Tag))
        {
            var tag = request.Tag.Trim().ToLowerInvariant();
            query = query.Where(d => d.TagsCsv.ToLower().Contains(tag));
        }

        if (!string.IsNullOrWhiteSpace(request.GameVersion))
        {
            var ver = request.GameVersion.Trim();
            query = query.Where(d => d.GameVersionsCsv.Contains(ver));
        }

        if (!string.IsNullOrWhiteSpace(request.Query))
        {
            var term = request.Query.Trim().ToLowerInvariant();
            query = query.Where(d =>
                d.Title.ToLower().Contains(term)
                || d.Summary.ToLower().Contains(term)
                || d.AuthorName.ToLower().Contains(term)
                || d.TagsCsv.ToLower().Contains(term)
                || d.GameName.ToLower().Contains(term));
        }

        if (request.IsPaid.HasValue)
        {
            query = query.Where(d => d.IsPaid == request.IsPaid.Value);
        }

        query = request.SortBy.ToLowerInvariant() switch
        {
            "newest" or "updated" => query.OrderByDescending(d => d.UpdatedAtUtc),
            "downloads" or "popular" => query.OrderByDescending(d => d.UniqueDownloads).ThenByDescending(d => d.EndorsementCount),
            "endorsed" => query.OrderByDescending(d => d.EndorsementCount).ThenByDescending(d => d.UniqueDownloads),
            "price_asc" => query.OrderBy(d => d.IsPaid ? d.PriceCents : 0).ThenByDescending(d => d.UniqueDownloads),
            "price_desc" => query.OrderByDescending(d => d.IsPaid ? d.PriceCents : 0).ThenByDescending(d => d.UniqueDownloads),
            "rating" => query.OrderByDescending(d => d.AverageRating).ThenByDescending(d => d.ReviewCount),
            _ => query.OrderByDescending(d => d.TrendScore).ThenByDescending(d => d.UniqueDownloads)
        };

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(d => new SearchModHit(
                d.Id, d.GameSlug, d.GameName, d.CategoryId, d.Slug, d.Title, d.Summary, d.AuthorName,
                d.ThumbnailUrl, d.IsAdultContent, d.UniqueDownloads, d.EndorsementCount, d.TrendScore,
                d.TagsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries), d.UpdatedAtUtc,
                d.IsPaid, d.PriceCents, d.AverageRating, d.ReviewCount, d.PrimaryAuthorId))
            .ToListAsync(cancellationToken);

        return AppResult.Success(new PagedResponse<SearchModHit>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<ModForge.SharedKernel.Results.Result<IReadOnlyList<string>>> SuggestAsync(string query, int limit = 8, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return AppResult.Success<IReadOnlyList<string>>([]);
        }

        var term = query.Trim().ToLowerInvariant();
        var titles = await dbContext.Documents.AsNoTracking()
            .Where(d => !d.IsAdultContent && (d.Title.ToLower().Contains(term) || d.GameName.ToLower().Contains(term)))
            .OrderByDescending(d => d.TrendScore)
            .Select(d => d.Title)
            .Take(Math.Clamp(limit, 1, 20))
            .ToListAsync(cancellationToken);

        return AppResult.Success<IReadOnlyList<string>>(titles);
    }

    public async Task<ModForge.SharedKernel.Results.Result<IReadOnlyList<SearchAutocompleteHit>>> AutocompleteAsync(
        string query,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return AppResult.Success<IReadOnlyList<SearchAutocompleteHit>>([]);
        }

        var term = query.Trim().ToLowerInvariant();
        var hits = await dbContext.Documents.AsNoTracking()
            .Where(d => !d.IsAdultContent
                && (d.Title.ToLower().Contains(term)
                    || d.GameName.ToLower().Contains(term)
                    || d.TagsCsv.ToLower().Contains(term)))
            .OrderByDescending(d => d.TrendScore)
            .Take(Math.Clamp(limit, 1, 20))
            .Select(d => new SearchAutocompleteHit(
                d.Id, d.Slug, d.GameSlug, d.GameName, d.Title, d.ThumbnailUrl, d.IsPaid, d.PriceCents, d.PrimaryAuthorId))
            .ToListAsync(cancellationToken);

        return AppResult.Success<IReadOnlyList<SearchAutocompleteHit>>(hits);
    }

    public async Task<ModForge.SharedKernel.Results.Result<SearchModHit>> GetRandomModAsync(
        string? gameSlug = null,
        bool includeAdult = false,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Documents.AsNoTracking();
        if (!includeAdult)
        {
            query = query.Where(d => !d.IsAdultContent);
        }

        if (!string.IsNullOrWhiteSpace(gameSlug))
        {
            var normalizedGameSlug = gameSlug.Trim().ToLowerInvariant();
            query = query.Where(d => d.GameSlug == normalizedGameSlug);
        }

        var total = await query.CountAsync(cancellationToken);
        if (total == 0)
        {
            return AppResult.Failure<SearchModHit>(
                ModForge.SharedKernel.Results.Error.NotFound("mod.not_found", "No matching mods found."));
        }

        var offset = Random.Shared.Next(0, total);
        var hit = await query
            .OrderBy(d => d.Id)
            .Skip(offset)
            .Take(1)
            .Select(d => new SearchModHit(
                d.Id, d.GameSlug, d.GameName, d.CategoryId, d.Slug, d.Title, d.Summary, d.AuthorName,
                d.ThumbnailUrl, d.IsAdultContent, d.UniqueDownloads, d.EndorsementCount, d.TrendScore,
                d.TagsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries), d.UpdatedAtUtc,
                d.IsPaid, d.PriceCents, d.AverageRating, d.ReviewCount, d.PrimaryAuthorId))
            .FirstOrDefaultAsync(cancellationToken);

        return hit is null
            ? AppResult.Failure<SearchModHit>(
                ModForge.SharedKernel.Results.Error.NotFound("mod.not_found", "No matching mods found."))
            : AppResult.Success(hit);
    }

    public async Task HandleGameUpdatedAsync(
        Guid gameId,
        string gameSlug,
        string gameName,
        bool isDeleted,
        CancellationToken cancellationToken = default)
    {
        _ = gameId;
        var normalizedSlug = gameSlug.Trim().ToLowerInvariant();
        if (isDeleted)
        {
            var docsToDelete = await dbContext.Documents
                .Where(d => d.GameSlug == normalizedSlug)
                .Select(d => d.Id)
                .ToListAsync(cancellationToken);

            await dbContext.Documents
                .Where(d => d.GameSlug == normalizedSlug)
                .ExecuteDeleteAsync(cancellationToken);

            if (UseMeilisearch() && docsToDelete.Count > 0)
            {
                try
                {
                    var index = CreateClient().Index(searchOptions.Value.ModsIndexName);
                    foreach (var id in docsToDelete)
                    {
                        await index.DeleteOneDocumentAsync(id.ToString(), cancellationToken);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Meilisearch bulk delete failed for game {GameSlug}.", normalizedSlug);
                }
            }

            return;
        }

        await dbContext.Documents
            .Where(d => d.GameSlug == normalizedSlug)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.GameName, gameName), cancellationToken);

        if (UseMeilisearch())
        {
            var updatedDocs = await dbContext.Documents.AsNoTracking()
                .Where(d => d.GameSlug == normalizedSlug)
                .ToListAsync(cancellationToken);
            if (updatedDocs.Count > 0)
            {
                await TryPushToMeilisearchAsync(updatedDocs, cancellationToken);
            }
        }
    }

    public async Task IndexModAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null || !mod.IsPublished || mod.IsQuarantined)
        {
            await RemoveModAsync(modId, cancellationToken);
            return;
        }

        var doc = MapDocument(mod);
        var existing = await dbContext.Documents.FirstOrDefaultAsync(d => d.Id == mod.Id, cancellationToken);
        if (existing is null)
        {
            dbContext.Documents.Add(doc);
        }
        else
        {
            dbContext.Entry(existing).CurrentValues.SetValues(doc);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (UseMeilisearch())
        {
            await TryPushToMeilisearchAsync([doc], cancellationToken);
        }
    }

    public async Task RemoveModAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.Documents.FirstOrDefaultAsync(d => d.Id == modId, cancellationToken);
        if (existing is not null)
        {
            dbContext.Documents.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (UseMeilisearch())
        {
            try
            {
                var client = CreateClient();
                await client.Index(searchOptions.Value.ModsIndexName).DeleteOneDocumentAsync(modId.ToString(), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Meilisearch delete failed for mod {ModId}.", modId);
            }
        }
    }

    public async Task<int> ReindexAllAsync(CancellationToken cancellationToken = default)
    {
        var published = await modLookup.ListAllPublishedForIndexingAsync(cancellationToken);
        var docs = published.Select(MapDocument).ToList();

        var existing = await dbContext.Documents.ToListAsync(cancellationToken);
        dbContext.Documents.RemoveRange(existing);
        dbContext.Documents.AddRange(docs);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (UseMeilisearch() && docs.Count > 0)
        {
            await TryPushToMeilisearchAsync(docs, cancellationToken);
        }

        return docs.Count;
    }

    private bool UseMeilisearch() =>
        string.Equals(searchOptions.Value.Provider, SearchOptions.MeilisearchProvider, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(searchOptions.Value.Url);

    private MeilisearchClient CreateClient() =>
        new(searchOptions.Value.Url!, searchOptions.Value.ApiKey);

    private async Task TryPushToMeilisearchAsync(IReadOnlyList<SearchModDocument> docs, CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateClient();
            var index = client.Index(searchOptions.Value.ModsIndexName);
            await index.AddDocumentsAsync(docs, "id", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to sync documents to Meilisearch; database fallback remains active.");
        }
    }

    private async Task<PagedResponse<SearchModHit>?> TrySearchMeilisearchAsync(
        SearchModsRequest request,
        PagedRequest paging,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateClient();
            var index = client.Index(searchOptions.Value.ModsIndexName);
            var filters = new List<string>();
            if (!request.IncludeAdult) filters.Add("isAdultContent = false");
            if (!string.IsNullOrWhiteSpace(request.GameSlug)) filters.Add($"gameSlug = \"{request.GameSlug.ToLowerInvariant()}\"");

            var response = await index.SearchAsync<SearchModDocument>(
                request.Query ?? string.Empty,
                new SearchQuery
                {
                    Offset = paging.Skip,
                    Limit = paging.NormalizedPageSize,
                    Filter = filters.Count > 0 ? string.Join(" AND ", filters) : null
                },
                cancellationToken);

            var hits = response.Hits.Select(d => new SearchModHit(
                d.Id, d.GameSlug, d.GameName, d.CategoryId, d.Slug, d.Title, d.Summary, d.AuthorName,
                d.ThumbnailUrl, d.IsAdultContent, d.UniqueDownloads, d.EndorsementCount, d.TrendScore,
                d.TagsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries), d.UpdatedAtUtc,
                d.IsPaid, d.PriceCents, d.AverageRating, d.ReviewCount, d.PrimaryAuthorId)).ToList();

            return new PagedResponse<SearchModHit>(hits, paging.NormalizedPage, paging.NormalizedPageSize, hits.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Meilisearch query failed; falling back to database search.");
            return null;
        }
    }

    private static SearchModDocument MapDocument(ModLookupDto mod)
    {
        var ageDays = Math.Max(1.0, (DateTimeOffset.UtcNow - mod.UpdatedAtUtc).TotalDays);
        var trendScore = Math.Round(((mod.EndorsementCount * 8.0) + mod.UniqueDownloads) / Math.Pow(ageDays + 2.0, 0.35), 2);

        return new SearchModDocument
        {
            Id = mod.Id,
            GameSlug = mod.GameSlug,
            GameName = mod.GameName,
            CategoryId = mod.CategoryId,
            Slug = mod.Slug,
            Title = mod.Title,
            Summary = mod.Summary,
            AuthorName = mod.AuthorName,
            PrimaryAuthorId = mod.PrimaryAuthorId,
            ThumbnailUrl = mod.ThumbnailUrl,
            IsAdultContent = mod.IsAdultContent,
            IsPaid = mod.IsPaid,
            PriceCents = mod.PriceCents,
            AverageRating = mod.AverageRating,
            ReviewCount = mod.ReviewCount,
            UniqueDownloads = mod.UniqueDownloads,
            EndorsementCount = mod.EndorsementCount,
            TrendScore = trendScore,
            TagsCsv = string.Join(',', mod.Tags),
            GameVersionsCsv = string.Join(',', mod.CompatibleGameVersions),
            UpdatedAtUtc = mod.UpdatedAtUtc
        };
    }
}

public sealed class ModPublishedSearchSyncHandler(ISearchService searchService) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => ModPublishedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<ModPublishedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is not null)
        {
            await searchService.IndexModAsync(evt.ModId, cancellationToken);
        }
    }
}

public sealed class ModUpdatedSearchSyncHandler(ISearchService searchService) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => ModUpdatedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<ModUpdatedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is not null)
        {
            await searchService.IndexModAsync(evt.ModId, cancellationToken);
        }
    }
}

public sealed class ModRemovedSearchSyncHandler(ISearchService searchService) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => ModRemovedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<ModRemovedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is not null)
        {
            await searchService.RemoveModAsync(evt.ModId, cancellationToken);
        }
    }
}

public sealed class GameUpdatedSearchSyncHandler(ISearchService searchService) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => GameUpdatedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<GameUpdatedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is not null)
        {
            await searchService.HandleGameUpdatedAsync(evt.GameId, evt.GameSlug, evt.GameName, evt.IsDeleted, cancellationToken);
        }
    }
}

public static class SearchModuleExtensions
{
    public static IServiceCollection AddSearchModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<SearchDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Search));

        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IIntegrationEventHandler, ModPublishedSearchSyncHandler>();
        services.AddScoped<IIntegrationEventHandler, ModUpdatedSearchSyncHandler>();
        services.AddScoped<IIntegrationEventHandler, ModRemovedSearchSyncHandler>();
        services.AddScoped<IIntegrationEventHandler, GameUpdatedSearchSyncHandler>();
        return services;
    }

    public static RouteGroupBuilder MapSearchEndpoints(this RouteGroupBuilder api, Func<AppResult, IResult> mapResult)
    {
        var search = api.MapGroup("/search").WithTags("Search");

        search.MapGet("/mods", async (
            string? q, string? gameSlug, Guid? categoryId, string? tag, string? gameVersion,
            bool? includeAdult, bool? isPaid, string? sortBy, int? page, int? pageSize,
            ISearchService service, CancellationToken ct) =>
        {
            var result = await service.SearchModsAsync(
                new SearchModsRequest(q, gameSlug, categoryId, tag, gameVersion, includeAdult ?? false, sortBy ?? "trending", page ?? 1, pageSize ?? 20, isPaid),
                ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        search.MapGet("/suggestions", async (string? q, int? limit, ISearchService service, CancellationToken ct) =>
        {
            var result = await service.SuggestAsync(q ?? string.Empty, limit ?? 8, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        search.MapGet("/autocomplete", async (string? q, int? limit, ISearchService service, CancellationToken ct) =>
        {
            var result = await service.AutocompleteAsync(q ?? string.Empty, limit ?? 8, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        search.MapGet("/random", async (string? gameSlug, bool? includeAdult, ISearchService service, CancellationToken ct) =>
        {
            var result = await service.GetRandomModAsync(gameSlug, includeAdult ?? false, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        search.MapPost("/reindex", async (ISearchService service, CancellationToken ct) =>
        {
            var count = await service.ReindexAllAsync(ct);
            return Results.Ok(new { indexedCount = count });
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        return api;
    }
}
