using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Games.Contracts;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;

namespace ModForge.Modules.Collections;

public sealed class ModCollection : Entity
{
    public Guid GameId { get; set; }
    public string GameSlug { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public Guid CuratorUserId { get; set; }
    public string CuratorNameSnapshot { get; set; } = string.Empty;
    public bool IsAdultContent { get; set; }
    public bool IsPublished { get; set; } = true;
    public int LatestRevisionNumber { get; set; } = 1;
    public long DownloadCount { get; set; }
    public ICollection<CollectionRevision> Revisions { get; set; } = [];
}

public sealed class CollectionRevision : Entity
{
    public Guid CollectionId { get; set; }
    public int RevisionNumber { get; set; }
    public string GameVersion { get; set; } = string.Empty;
    public string? Changelog { get; set; }
    public ICollection<CollectionItem> Items { get; set; } = [];
}

public sealed class CollectionItem : Entity
{
    public Guid RevisionId { get; set; }
    public Guid ModId { get; set; }
    public Guid ModFileId { get; set; }
    public string ModTitleSnapshot { get; set; } = string.Empty;
    public string PinnedVersion { get; set; } = string.Empty;
    public bool IsRequired { get; set; } = true;
    public int LoadOrder { get; set; }
    public string? InstallNotes { get; set; }
}

public sealed class CollectionsDbContext(DbContextOptions<CollectionsDbContext> options) : DbContext(options)
{
    public DbSet<ModCollection> Collections => Set<ModCollection>();
    public DbSet<CollectionRevision> Revisions => Set<CollectionRevision>();
    public DbSet<CollectionItem> Items => Set<CollectionItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Collections);

        modelBuilder.Entity<ModCollection>(e =>
        {
            e.ToTable("collections");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(160).IsRequired();
            e.HasIndex(x => new { x.GameSlug, x.Slug }).IsUnique();
            e.HasMany(x => x.Revisions).WithOne().HasForeignKey(r => r.CollectionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CollectionRevision>(e =>
        {
            e.ToTable("collection_revisions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CollectionId, x.RevisionNumber }).IsUnique();
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CollectionItem>().ToTable("collection_items").HasKey(x => x.Id);
    }
}

public sealed record CollectionItemRequest(Guid ModId, Guid ModFileId, bool IsRequired, int LoadOrder, string? InstallNotes);
public sealed record CreateCollectionRequest(string GameSlug, string Title, string Summary, string GameVersion, bool IsAdultContent, IReadOnlyList<CollectionItemRequest> Items);
public sealed record PublishRevisionRequest(string GameVersion, string? Changelog, IReadOnlyList<CollectionItemRequest> Items);
public sealed record CollectionManifestItemDto(
    int LoadOrder,
    string ModTitle,
    string Version,
    string FileName,
    string Sha256Hex,
    bool IsRequired,
    string? InstallNotes);
public sealed record CollectionManifestDto(
    string Title,
    string GameSlug,
    string GameVersion,
    int RevisionNumber,
    IReadOnlyList<CollectionManifestItemDto> Items);
public sealed record CollectionManifestFileResult(
    string FileName,
    string ContentType,
    byte[] Content);

public static class CollectionManifestFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string FormatJson(CollectionManifestDto manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return JsonSerializer.Serialize(manifest, JsonOptions);
    }

    public static string FormatText(CollectionManifestDto manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var builder = new StringBuilder();
        builder.AppendLine($"# {manifest.Title}");
        builder.AppendLine($"# Game: {manifest.GameSlug} | GameVersion: {manifest.GameVersion} | Revision: {manifest.RevisionNumber}");
        builder.AppendLine($"# Total Mods: {manifest.Items.Count}");
        builder.AppendLine();

        foreach (var item in manifest.Items.OrderBy(i => i.LoadOrder))
        {
            var requirementLabel = item.IsRequired ? "REQUIRED" : "OPTIONAL";
            builder.AppendLine($"[{item.LoadOrder:D3}] ({requirementLabel}) {item.ModTitle} v{item.Version}");
            builder.AppendLine($"      File: {item.FileName}");
            if (!string.IsNullOrWhiteSpace(item.Sha256Hex))
            {
                builder.AppendLine($"      SHA256: {item.Sha256Hex}");
            }

            if (!string.IsNullOrWhiteSpace(item.InstallNotes))
            {
                builder.AppendLine($"      Notes: {item.InstallNotes}");
            }
        }

        return builder.ToString();
    }
}

public interface ICollectionService
{
    Task<Result<PagedResponse<ModCollection>>> ListAsync(string? gameSlug, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ModCollection>> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<Result<CollectionManifestFileResult>> BuildManifestAsync(string slug, string format, CancellationToken cancellationToken = default);
    Task<Result<ModCollection>> CreateAsync(Guid curatorId, CreateCollectionRequest request, CancellationToken cancellationToken = default);
    Task<Result<CollectionRevision>> PublishRevisionAsync(Guid collectionId, Guid curatorId, PublishRevisionRequest request, CancellationToken cancellationToken = default);
}

public sealed class CollectionService(
    CollectionsDbContext dbContext,
    IGameLookupService gameLookup,
    IModLookupService modLookup,
    IUserDirectoryService userDirectory) : ICollectionService
{
    private const string JsonManifestFormat = "json";
    private const string TextManifestFormat = "txt";

    public async Task<Result<PagedResponse<ModCollection>>> ListAsync(string? gameSlug, PagedRequest paging, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Collections.AsNoTracking().Include(c => c.Revisions).ThenInclude(r => r.Items).Where(c => c.IsPublished);
        if (!string.IsNullOrWhiteSpace(gameSlug)) query = query.Where(c => c.GameSlug == gameSlug.ToLowerInvariant());
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(c => c.UpdatedAtUtc).Skip(paging.Skip).Take(paging.NormalizedPageSize).ToListAsync(cancellationToken);
        return Result.Success(new PagedResponse<ModCollection>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<ModCollection>> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        var collection = await dbContext.Collections.AsNoTracking()
            .Include(c => c.Revisions.OrderByDescending(r => r.RevisionNumber))
            .ThenInclude(r => r.Items.OrderBy(i => i.LoadOrder))
            .FirstOrDefaultAsync(c => c.Slug == slug.ToLowerInvariant(), cancellationToken);

        return collection is null
            ? Result.Failure<ModCollection>(Error.NotFound("collection.not_found", "Collection not found."))
            : Result.Success(collection);
    }

    public async Task<Result<CollectionManifestFileResult>> BuildManifestAsync(
        string slug,
        string format,
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = string.IsNullOrWhiteSpace(format)
            ? JsonManifestFormat
            : format.Trim().ToLowerInvariant();

        if (normalizedFormat is not (JsonManifestFormat or TextManifestFormat))
        {
            return Result.Failure<CollectionManifestFileResult>(
                Error.Validation("collection.invalid_manifest_format", "Supported manifest formats are 'json' and 'txt'."));
        }

        var collectionResult = await GetBySlugAsync(slug, cancellationToken);
        if (collectionResult.IsFailure)
        {
            return Result.Failure<CollectionManifestFileResult>(collectionResult.Error);
        }

        var collection = collectionResult.Value;
        var latestRevision = collection.Revisions
            .OrderByDescending(r => r.RevisionNumber)
            .FirstOrDefault();

        var orderedItems = latestRevision?.Items.OrderBy(i => i.LoadOrder).ToList() ?? [];
        var uniqueFileIds = orderedItems
            .Select(i => i.ModFileId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        var fileMap = new Dictionary<Guid, ModFileLookupDto>(uniqueFileIds.Length);
        foreach (var fileId in uniqueFileIds)
        {
            var file = await modLookup.GetFileByIdAsync(fileId, cancellationToken);
            if (file is not null)
            {
                fileMap[fileId] = file;
            }
        }

        var manifestItems = orderedItems
            .Select(item =>
            {
                fileMap.TryGetValue(item.ModFileId, out var file);
                return new CollectionManifestItemDto(
                    item.LoadOrder,
                    item.ModTitleSnapshot,
                    item.PinnedVersion,
                    file?.FileName ?? string.Empty,
                    file?.Sha256Hex ?? string.Empty,
                    item.IsRequired,
                    item.InstallNotes);
            })
            .ToList();

        var manifest = new CollectionManifestDto(
            collection.Title,
            collection.GameSlug,
            latestRevision?.GameVersion ?? string.Empty,
            latestRevision?.RevisionNumber ?? collection.LatestRevisionNumber,
            manifestItems);

        var safeSlug = SlugGenerator.Generate(collection.Slug);
        if (normalizedFormat == TextManifestFormat)
        {
            var textPayload = CollectionManifestFormatter.FormatText(manifest);
            return Result.Success(new CollectionManifestFileResult(
                $"{safeSlug}-load-order.txt",
                "text/plain; charset=utf-8",
                Encoding.UTF8.GetBytes(textPayload)));
        }

        var jsonPayload = CollectionManifestFormatter.FormatJson(manifest);
        return Result.Success(new CollectionManifestFileResult(
            $"{safeSlug}-manifest.json",
            "application/json; charset=utf-8",
            Encoding.UTF8.GetBytes(jsonPayload)));
    }

    public async Task<Result<ModCollection>> CreateAsync(Guid curatorId, CreateCollectionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.GameSlug)
            || string.IsNullOrWhiteSpace(request.Title)
            || string.IsNullOrWhiteSpace(request.Summary)
            || string.IsNullOrWhiteSpace(request.GameVersion)
            || request.Items is null)
        {
            return Result.Failure<ModCollection>(Error.Validation("validation.failed", "Required collection fields are missing."));
        }

        var game = await gameLookup.GetBySlugAsync(request.GameSlug, cancellationToken);
        if (game is null) return Result.Failure<ModCollection>(Error.NotFound("game.not_found", "Game not found."));
        var curator = await userDirectory.GetSummaryAsync(curatorId, cancellationToken);

        var slug = $"{SlugGenerator.Generate(request.Title)}-{Guid.NewGuid().ToString("N")[..6]}";
        var collection = new ModCollection
        {
            GameId = game.Id,
            GameSlug = game.Slug,
            Slug = slug,
            Title = request.Title.Trim(),
            Summary = request.Summary.Trim(),
            CuratorUserId = curatorId,
            CuratorNameSnapshot = curator?.DisplayName ?? "Curator",
            IsAdultContent = request.IsAdultContent,
            LatestRevisionNumber = 1
        };

        var revision = await BuildRevisionAsync(collection.Id, 1, request.GameVersion, "Initial revision", request.Items, cancellationToken);
        collection.Revisions.Add(revision);

        dbContext.Collections.Add(collection);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(collection);
    }

    public async Task<Result<CollectionRevision>> PublishRevisionAsync(Guid collectionId, Guid curatorId, PublishRevisionRequest request, CancellationToken cancellationToken = default)
    {
        var collection = await dbContext.Collections.FirstOrDefaultAsync(c => c.Id == collectionId, cancellationToken);
        if (collection is null) return Result.Failure<CollectionRevision>(Error.NotFound("collection.not_found", "Collection not found."));
        if (collection.CuratorUserId != curatorId) return Result.Failure<CollectionRevision>(Error.Forbidden("collection.forbidden", "Forbidden."));

        collection.LatestRevisionNumber++;
        var revision = await BuildRevisionAsync(collection.Id, collection.LatestRevisionNumber, request.GameVersion, request.Changelog, request.Items, cancellationToken);
        dbContext.Revisions.Add(revision);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(revision);
    }

    private async Task<CollectionRevision> BuildRevisionAsync(
        Guid collectionId,
        int revisionNumber,
        string gameVersion,
        string? changelog,
        IReadOnlyList<CollectionItemRequest> items,
        CancellationToken cancellationToken)
    {
        var revision = new CollectionRevision
        {
            CollectionId = collectionId,
            RevisionNumber = revisionNumber,
            GameVersion = gameVersion.Trim(),
            Changelog = changelog?.Trim()
        };

        var modMap = await modLookup.GetByIdsAsync(items.Select(i => i.ModId).Distinct().ToArray(), cancellationToken);
        foreach (var req in items.OrderBy(i => i.LoadOrder))
        {
            var file = await modLookup.GetFileByIdAsync(req.ModFileId, cancellationToken);
            revision.Items.Add(new CollectionItem
            {
                ModId = req.ModId,
                ModFileId = req.ModFileId,
                ModTitleSnapshot = modMap.TryGetValue(req.ModId, out var m) ? m.Title : "Unknown Mod",
                PinnedVersion = file?.Version ?? "1.0.0",
                IsRequired = req.IsRequired,
                LoadOrder = req.LoadOrder,
                InstallNotes = req.InstallNotes?.Trim()
            });
        }

        return revision;
    }
}

public static class CollectionsModuleExtensions
{
    public static IServiceCollection AddCollectionsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<CollectionsDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Collections));
        services.AddScoped<ICollectionService, CollectionService>();
        return services;
    }

    public static RouteGroupBuilder MapCollectionsEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var collections = api.MapGroup("/collections").WithTags("Collections");

        collections.MapGet("/", async (string? gameSlug, int? page, int? pageSize, ICollectionService service, CancellationToken ct) =>
        {
            var result = await service.ListAsync(gameSlug, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        collections.MapGet("/{slug}", async (string slug, ICollectionService service, CancellationToken ct) =>
        {
            var result = await service.GetBySlugAsync(slug, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        collections.MapGet("/{slug}/manifest", async (string slug, string? format, ICollectionService service, CancellationToken ct) =>
        {
            var result = await service.BuildManifestAsync(slug, format ?? "json", ct);
            return result.IsSuccess
                ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
                : mapResult(result);
        }).AllowAnonymous();

        collections.MapPost("/", async (CreateCollectionRequest request, ICurrentUser user, ICollectionService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.CreateAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/collections/{result.Value.Slug}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        collections.MapPost("/{collectionId:guid}/revisions", async (Guid collectionId, PublishRevisionRequest request, ICurrentUser user, ICollectionService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.PublishRevisionAsync(collectionId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/collections/{collectionId}/revisions", result.Value) : mapResult(result);
        }).RequireAuthorization();

        return api;
    }
}
