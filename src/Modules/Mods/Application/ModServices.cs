using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModForge.Modules.Games.Contracts;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Mods.Domain;
using ModForge.Modules.Mods.Infrastructure;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;

namespace ModForge.Modules.Mods.Application;

public sealed record ModSummaryResponse(
    Guid Id,
    string GameSlug,
    string GameName,
    Guid CategoryId,
    string Slug,
    string Title,
    string Summary,
    string AuthorName,
    string? ThumbnailUrl,
    string CurrentVersion,
    ModStatus Status,
    bool IsAdultContent,
    long TotalDownloads,
    long UniqueDownloads,
    long EndorsementCount,
    IReadOnlyList<string> Tags,
    DateTimeOffset UpdatedAtUtc,
    bool IsPaid = false,
    long PriceCents = 0,
    double AverageRating = 0,
    int ReviewCount = 0,
    Guid? PrimaryAuthorId = null);

public sealed record ModFileResponse(
    Guid Id,
    string DisplayName,
    string FileName,
    string Version,
    ModFileCategory Category,
    string? Description,
    string? Changelog,
    long FileSizeBytes,
    string Sha256Hex,
    FileScanStatus ScanStatus,
    long DownloadCount,
    long UniqueDownloadCount,
    bool IsPrimary,
    DateTimeOffset CreatedAtUtc);

public sealed record ModDependencyResponse(Guid Id, Guid? RequiredModId, string? ExternalName, string? ExternalUrl, DependencyType Type, string? Notes);
public sealed record ModConflictResponse(Guid Id, Guid? ConflictingModId, string? ExternalName, string Reason);
public sealed record ModMediaResponse(Guid Id, string Url, string Caption, bool IsVideo, int SortOrder);
public sealed record ModTranslationResponse(string Language, string Title, string Summary, string DescriptionMarkdown);

public sealed record ModDetailResponse(
    Guid Id,
    Guid GameId,
    string GameSlug,
    string GameName,
    Guid CategoryId,
    string Slug,
    string Title,
    string Summary,
    string DescriptionMarkdown,
    string? ChangelogMarkdown,
    string? InstallInstructions,
    string? ThumbnailUrl,
    string PrimaryLanguage,
    Guid PrimaryAuthorId,
    string AuthorName,
    string CurrentVersion,
    ModStatus Status,
    bool IsAdultContent,
    bool AllowComments,
    bool AllowBugReports,
    RedistributionPermission RedistributionPolicy,
    string? PermissionsNote,
    long TotalDownloads,
    long UniqueDownloads,
    long EndorsementCount,
    long ViewCount,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> CompatibleGameVersions,
    IReadOnlyList<ModFileResponse> Files,
    IReadOnlyList<ModDependencyResponse> Dependencies,
    IReadOnlyList<ModConflictResponse> Conflicts,
    IReadOnlyList<ModMediaResponse> MediaItems,
    IReadOnlyList<ModTranslationResponse> Translations,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? PublishedAtUtc,
    bool IsPaid = false,
    long PriceCents = 0,
    double AverageRating = 0,
    int ReviewCount = 0);

public sealed record CreateModRequest(
    Guid GameId,
    Guid CategoryId,
    string Title,
    string Summary,
    string DescriptionMarkdown,
    string? ChangelogMarkdown,
    string? InstallInstructions,
    string? ThumbnailUrl,
    string CurrentVersion,
    bool IsAdultContent,
    bool PublishImmediately,
    RedistributionPermission RedistributionPolicy,
    string? PermissionsNote,
    IReadOnlyList<string>? Tags,
    IReadOnlyList<string>? CompatibleGameVersions,
    bool IsPaid = false,
    long PriceCents = 0);

public sealed record UpdateModRequest(
    string Title,
    string Summary,
    string DescriptionMarkdown,
    string? ChangelogMarkdown,
    string? InstallInstructions,
    string? ThumbnailUrl,
    string CurrentVersion,
    bool IsAdultContent,
    bool AllowComments,
    bool AllowBugReports,
    RedistributionPermission RedistributionPolicy,
    string? PermissionsNote,
    IReadOnlyList<string>? Tags,
    IReadOnlyList<string>? CompatibleGameVersions,
    bool IsPaid = false,
    long PriceCents = 0);

public sealed record AdminUpdateModRequest(
    string Title,
    string Summary,
    string DescriptionMarkdown,
    IReadOnlyList<string>? Tags,
    string? ThumbnailUrl,
    IReadOnlyList<string>? CompatibleGameVersions,
    bool IsPaid,
    long PriceCents,
    ModStatus Status,
    bool IsAdultContent);

public sealed record AdminModResponse(
    Guid Id,
    Guid GameId,
    string GameSlug,
    string GameName,
    string Slug,
    string Title,
    string Summary,
    string AuthorName,
    string? ThumbnailUrl,
    string CurrentVersion,
    ModStatus Status,
    bool IsAdultContent,
    bool IsPaid,
    long PriceCents,
    double AverageRating,
    int ReviewCount,
    bool IsDeleted,
    long TotalDownloads,
    int FileCount,
    DateTimeOffset UpdatedAtUtc);

public sealed record RegisterModFileRequest(
    string DisplayName,
    string FileName,
    string Version,
    ModFileCategory Category,
    string? Description,
    string? Changelog,
    string StorageKey,
    long FileSizeBytes,
    string Sha256Hex,
    bool IsPrimary);

public sealed record AddDependencyRequest(Guid? RequiredModId, string? ExternalName, string? ExternalUrl, DependencyType Type, string? Notes);
public sealed record AddConflictRequest(Guid? ConflictingModId, string? ExternalName, string Reason);
public sealed record AddMediaRequest(string Url, string Caption, bool IsVideo, int SortOrder = 0);
public sealed record UpsertTranslationRequest(string Language, string Title, string Summary, string DescriptionMarkdown);

public sealed record ModFilterRequest(
    string? Query = null,
    Guid? CategoryId = null,
    string? Tag = null,
    string? GameVersion = null,
    bool IncludeAdult = false,
    string SortBy = "popular",
    int Page = 1,
    int PageSize = 20,
    bool? IsPaid = null);

public interface IModService
{
    Task<Result<PagedResponse<ModSummaryResponse>>> ListByGameAsync(string gameSlug, ModFilterRequest filter, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<ModSummaryResponse>>> ListByAuthorAsync(Guid authorUserId, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> GetBySlugAsync(string gameSlug, string modSlug, bool includeNonPublished, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> GetByIdAsync(Guid modId, bool includeNonPublished, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> CreateAsync(Guid authorId, CreateModRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> UpdateAsync(Guid modId, Guid userId, bool isModerator, UpdateModRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> PublishAsync(Guid modId, Guid userId, bool isModerator, CancellationToken cancellationToken = default);
    Task<Result<ModFileResponse>> RegisterFileAsync(Guid modId, Guid userId, bool isModerator, RegisterModFileRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModDependencyResponse>> AddDependencyAsync(Guid modId, Guid userId, AddDependencyRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModConflictResponse>> AddConflictAsync(Guid modId, Guid userId, AddConflictRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModMediaResponse>> AddMediaAsync(Guid modId, Guid userId, AddMediaRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModTranslationResponse>> UpsertTranslationAsync(Guid modId, Guid userId, UpsertTranslationRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<AdminModResponse>>> AdminListModsAsync(string? query, string? gameSlug, bool includeDeleted, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ModDetailResponse>> AdminUpdateModAsync(Guid modId, AdminUpdateModRequest request, CancellationToken cancellationToken = default);
    Task<Result> AdminDeleteModAsync(Guid modId, CancellationToken cancellationToken = default);
    Task<Result> AdminDeleteModFileAsync(Guid modId, Guid fileId, CancellationToken cancellationToken = default);
}

public sealed class ModService(
    ModsDbContext dbContext,
    IGameLookupService gameLookup,
    IUserDirectoryService userDirectory,
    IOutboxWriter outboxWriter,
    IOptions<SecurityOptions> securityOptions,
    IClock clock,
    ILocalizer localizer,
    IActivityAuditService? activityAudit = null) : IModService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    public async Task<Result<PagedResponse<ModSummaryResponse>>> ListByGameAsync(
        string gameSlug,
        ModFilterRequest filter,
        CancellationToken cancellationToken = default)
    {
        var game = await gameLookup.GetBySlugAsync(gameSlug, cancellationToken);
        if (game is null)
        {
            return Result.Failure<PagedResponse<ModSummaryResponse>>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var query = dbContext.Mods
            .AsNoTracking()
            .Where(m => m.GameId == game.Id && m.Status == ModStatus.Published);

        if (!filter.IncludeAdult)
        {
            query = query.Where(m => !m.IsAdultContent);
        }

        if (filter.CategoryId.HasValue)
        {
            query = query.Where(m => m.CategoryId == filter.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Tag))
        {
            var tagSlug = SlugGenerator.Generate(filter.Tag);
            query = query.Where(m => m.Tags.Any(t => t.Slug == tagSlug));
        }

        if (!string.IsNullOrWhiteSpace(filter.GameVersion))
        {
            var ver = filter.GameVersion.Trim();
            query = query.Where(m => m.CompatibleVersions.Any(v => v.VersionLabel == ver));
        }

        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var term = filter.Query.Trim().ToLowerInvariant();
            query = query.Where(m =>
                m.Title.ToLower().Contains(term)
                || m.Summary.ToLower().Contains(term)
                || m.AuthorNameSnapshot.ToLower().Contains(term));
        }

        if (filter.IsPaid.HasValue)
        {
            query = query.Where(m => m.IsPaid == filter.IsPaid.Value);
        }

        query = filter.SortBy.ToLowerInvariant() switch
        {
            "newest" => query.OrderByDescending(m => m.PublishedAtUtc ?? m.CreatedAtUtc),
            "updated" => query.OrderByDescending(m => m.UpdatedAtUtc),
            "endorsed" => query.OrderByDescending(m => m.EndorsementCount).ThenByDescending(m => m.UniqueDownloads),
            "trending" => query.OrderByDescending(m => (m.EndorsementCount * 5) + m.UniqueDownloads),
            "price_asc" => query.OrderBy(m => m.IsPaid ? m.PriceCents : 0).ThenByDescending(m => m.UniqueDownloads),
            "price_desc" => query.OrderByDescending(m => m.IsPaid ? m.PriceCents : 0).ThenByDescending(m => m.UniqueDownloads),
            "rating" => query.OrderByDescending(m => m.AverageRating).ThenByDescending(m => m.ReviewCount),
            _ => query.OrderByDescending(m => m.UniqueDownloads).ThenByDescending(m => m.EndorsementCount)
        };

        var paging = new PagedRequest(filter.Page, filter.PageSize);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(m => new ModSummaryResponse(
                m.Id, m.GameSlug, game.Name, m.CategoryId, m.Slug, m.Title, m.Summary,
                m.AuthorNameSnapshot, m.ThumbnailUrl, m.CurrentVersion, m.Status,
                m.IsAdultContent, m.TotalDownloads, m.UniqueDownloads, m.EndorsementCount,
                m.Tags.Select(t => t.Slug).ToList(), m.UpdatedAtUtc,
                m.IsPaid, m.PriceCents, m.AverageRating, m.ReviewCount, m.PrimaryAuthorId))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<ModSummaryResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<PagedResponse<ModSummaryResponse>>> ListByAuthorAsync(
        Guid authorUserId,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Mods
            .AsNoTracking()
            .Where(m => m.PrimaryAuthorId == authorUserId || m.Authors.Any(a => a.UserId == authorUserId));

        var total = await query.LongCountAsync(cancellationToken);
        var mods = await query
            .OrderByDescending(m => m.UpdatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(m => new { Mod = m, Tags = m.Tags.Select(t => t.Slug).ToList() })
            .ToListAsync(cancellationToken);

        var games = await gameLookup.GetByIdsAsync(mods.Select(x => x.Mod.GameId).Distinct().ToArray(), cancellationToken);
        var items = mods.Select(x => new ModSummaryResponse(
            x.Mod.Id,
            x.Mod.GameSlug,
            games.TryGetValue(x.Mod.GameId, out var g) ? g.Name : x.Mod.GameSlug,
            x.Mod.CategoryId,
            x.Mod.Slug,
            x.Mod.Title,
            x.Mod.Summary,
            x.Mod.AuthorNameSnapshot,
            x.Mod.ThumbnailUrl,
            x.Mod.CurrentVersion,
            x.Mod.Status,
            x.Mod.IsAdultContent,
            x.Mod.TotalDownloads,
            x.Mod.UniqueDownloads,
            x.Mod.EndorsementCount,
            x.Tags,
            x.Mod.UpdatedAtUtc,
            x.Mod.IsPaid,
            x.Mod.PriceCents,
            x.Mod.AverageRating,
            x.Mod.ReviewCount,
            x.Mod.PrimaryAuthorId)).ToList();

        return Result.Success(new PagedResponse<ModSummaryResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<ModDetailResponse>> GetBySlugAsync(
        string gameSlug,
        string modSlug,
        bool includeNonPublished,
        CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods
            .Include(m => m.Tags)
            .Include(m => m.CompatibleVersions)
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .Include(m => m.Conflicts)
            .Include(m => m.MediaItems)
            .Include(m => m.Translations)
            .FirstOrDefaultAsync(m => m.GameSlug == gameSlug.ToLowerInvariant() && m.Slug == modSlug.ToLowerInvariant(), cancellationToken);

        if (mod is null || (!includeNonPublished && mod.Status != ModStatus.Published))
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        mod.ViewCount++;
        await dbContext.SaveChangesAsync(cancellationToken);

        var game = await gameLookup.GetByIdAsync(mod.GameId, cancellationToken);
        return Result.Success(MapDetail(mod, game?.Name ?? mod.GameSlug));
    }

    public async Task<Result<ModDetailResponse>> GetByIdAsync(
        Guid modId,
        bool includeNonPublished,
        CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods
            .AsNoTracking()
            .Include(m => m.Tags)
            .Include(m => m.CompatibleVersions)
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .Include(m => m.Conflicts)
            .Include(m => m.MediaItems)
            .Include(m => m.Translations)
            .FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);

        if (mod is null || (!includeNonPublished && mod.Status != ModStatus.Published))
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var game = await gameLookup.GetByIdAsync(mod.GameId, cancellationToken);
        return Result.Success(MapDetail(mod, game?.Name ?? mod.GameSlug));
    }

    public async Task<Result<ModDetailResponse>> CreateAsync(
        Guid authorId,
        CreateModRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Summary))
        {
            return Result.Failure<ModDetailResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var game = await gameLookup.GetByIdAsync(request.GameId, cancellationToken);
        if (game is null)
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("game.not_found", localizer.Get("game.not_found")));
        }

        var author = await userDirectory.GetSummaryAsync(authorId, cancellationToken);
        if (author is null)
        {
            return Result.Failure<ModDetailResponse>(Error.Unauthorized("auth.invalid_credentials", localizer.Get("auth.invalid_credentials")));
        }

        var baseSlug = SlugGenerator.Generate(request.Title);
        var slug = baseSlug;
        var suffix = 2;
        while (await dbContext.Mods.AnyAsync(m => m.GameSlug == game.Slug && m.Slug == slug, cancellationToken))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        var hasPreviousMods = await dbContext.Mods.AnyAsync(m => m.PrimaryAuthorId == authorId, cancellationToken);
        var targetStatus = ModStatus.Draft;
        if (request.PublishImmediately)
        {
            targetStatus = securityOptions.Value.RequireFirstModApproval && !hasPreviousMods
                ? ModStatus.PendingApproval
                : ModStatus.Published;
        }

        var now = clock.UtcNow;
        var mod = new Mod
        {
            GameId = game.Id,
            GameSlug = game.Slug,
            CategoryId = request.CategoryId,
            Slug = slug,
            Title = request.Title.Trim(),
            Summary = request.Summary.Trim(),
            DescriptionMarkdown = request.DescriptionMarkdown?.Trim() ?? string.Empty,
            ChangelogMarkdown = request.ChangelogMarkdown?.Trim(),
            InstallInstructions = request.InstallInstructions?.Trim(),
            ThumbnailUrl = request.ThumbnailUrl?.Trim(),
            PrimaryAuthorId = authorId,
            AuthorNameSnapshot = author.DisplayName,
            CurrentVersion = string.IsNullOrWhiteSpace(request.CurrentVersion) ? "1.0.0" : request.CurrentVersion.Trim(),
            Status = targetStatus,
            IsAdultContent = request.IsAdultContent,
            IsPaid = request.IsPaid && request.PriceCents > 0,
            PriceCents = request.IsPaid && request.PriceCents > 0 ? request.PriceCents : 0,
            RedistributionPolicy = request.RedistributionPolicy,
            PermissionsNote = request.PermissionsNote?.Trim(),
            PublishedAtUtc = targetStatus == ModStatus.Published ? now : null
        };

        mod.Authors.Add(new ModAuthor
        {
            UserId = authorId,
            IsPrimaryOwner = true,
            CanEditPage = true,
            CanUploadFiles = true,
            CanManageBugs = true,
            CanViewStats = true
        });

        foreach (var tag in (request.Tags ?? []).Select(SlugGenerator.Generate).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            mod.Tags.Add(new ModTag { Slug = tag });
        }

        foreach (var version in (request.CompatibleGameVersions ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            mod.CompatibleVersions.Add(new ModGameVersion { VersionLabel = version });
        }

        dbContext.Mods.Add(mod);
        await dbContext.SaveChangesAsync(cancellationToken);
        await userDirectory.PromoteToModAuthorAsync(authorId, cancellationToken);

        if (mod.Status == ModStatus.Published)
        {
            await outboxWriter.EnqueueAsync(
                new ModPublishedIntegrationEvent(Guid.NewGuid(), now, mod.Id, mod.GameId, mod.GameSlug, mod.Slug, mod.Title, authorId, mod.IsAdultContent),
                cancellationToken);
        }

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "mod.created",
            ActorUserId: authorId,
            ActorUserName: author.DisplayName,
            TargetType: "Mod",
            TargetId: mod.Id.ToString(),
            TargetTitle: mod.Title,
            Summary: $"Created mod '{mod.Title}' v{mod.CurrentVersion} for '{game.Name}' (Status={mod.Status}, IsPaid={mod.IsPaid}, PriceCents={mod.PriceCents})."), cancellationToken);

        return Result.Success(MapDetail(mod, game.Name));
    }

    public async Task<Result<ModDetailResponse>> UpdateAsync(
        Guid modId,
        Guid userId,
        bool isModerator,
        UpdateModRequest request,
        CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods
            .Include(m => m.Authors)
            .Include(m => m.Tags)
            .Include(m => m.CompatibleVersions)
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .Include(m => m.Conflicts)
            .Include(m => m.MediaItems)
            .Include(m => m.Translations)
            .FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);

        if (mod is null)
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var canEdit = isModerator || mod.Authors.Any(a => a.UserId == userId && (a.IsPrimaryOwner || a.CanEditPage));
        if (!canEdit)
        {
            return Result.Failure<ModDetailResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        if (request.IsPaid && request.PriceCents <= 0)
        {
            return Result.Failure<ModDetailResponse>(Error.Validation("mod.invalid_price", "Paid mods must have a positive price."));
        }

        var prevTitle = mod.Title;
        var prevVer = mod.CurrentVersion;
        var prevPrice = mod.PriceCents;
        mod.Title = request.Title.Trim();
        mod.Summary = request.Summary.Trim();
        mod.DescriptionMarkdown = request.DescriptionMarkdown.Trim();
        mod.ChangelogMarkdown = request.ChangelogMarkdown?.Trim();
        mod.InstallInstructions = request.InstallInstructions?.Trim();
        mod.ThumbnailUrl = request.ThumbnailUrl?.Trim();
        mod.CurrentVersion = request.CurrentVersion.Trim();
        mod.IsAdultContent = request.IsAdultContent;
        mod.IsPaid = request.IsPaid;
        mod.PriceCents = request.IsPaid ? request.PriceCents : 0;
        mod.AllowComments = request.AllowComments;
        mod.AllowBugReports = request.AllowBugReports;
        mod.RedistributionPolicy = request.RedistributionPolicy;
        mod.PermissionsNote = request.PermissionsNote?.Trim();

        if (request.Tags is not null)
        {
            dbContext.ModTags.RemoveRange(mod.Tags);
            foreach (var tag in request.Tags.Select(SlugGenerator.Generate).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                mod.Tags.Add(new ModTag { ModId = mod.Id, Slug = tag });
            }
        }

        if (request.CompatibleGameVersions is not null)
        {
            dbContext.ModGameVersions.RemoveRange(mod.CompatibleVersions);
            foreach (var ver in request.CompatibleGameVersions.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                mod.CompatibleVersions.Add(new ModGameVersion { ModId = mod.Id, VersionLabel = ver });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new ModUpdatedIntegrationEvent(Guid.NewGuid(), clock.UtcNow, mod.Id, mod.GameSlug, mod.Slug, mod.Title),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "mod.updated",
            ActorUserId: userId,
            TargetType: "Mod",
            TargetId: mod.Id.ToString(),
            TargetTitle: mod.Title,
            Summary: $"Updated mod '{prevTitle}' -> '{mod.Title}' (Version: '{prevVer}' -> '{mod.CurrentVersion}', PriceCents: {prevPrice} -> {mod.PriceCents})."), cancellationToken);

        var game = await gameLookup.GetByIdAsync(mod.GameId, cancellationToken);
        return Result.Success(MapDetail(mod, game?.Name ?? mod.GameSlug));
    }

    public async Task<Result<ModDetailResponse>> PublishAsync(
        Guid modId,
        Guid userId,
        bool isModerator,
        CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods
            .Include(m => m.Authors)
            .Include(m => m.Tags)
            .Include(m => m.CompatibleVersions)
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .Include(m => m.Conflicts)
            .Include(m => m.MediaItems)
            .Include(m => m.Translations)
            .FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);

        if (mod is null)
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var canPublish = isModerator || mod.Authors.Any(a => a.UserId == userId && a.IsPrimaryOwner);
        if (!canPublish)
        {
            return Result.Failure<ModDetailResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var now = clock.UtcNow;
        mod.Status = ModStatus.Published;
        mod.PublishedAtUtc ??= now;
        await dbContext.SaveChangesAsync(cancellationToken);

        await outboxWriter.EnqueueAsync(
            new ModPublishedIntegrationEvent(Guid.NewGuid(), now, mod.Id, mod.GameId, mod.GameSlug, mod.Slug, mod.Title, mod.PrimaryAuthorId, mod.IsAdultContent),
            cancellationToken);

        var game = await gameLookup.GetByIdAsync(mod.GameId, cancellationToken);
        return Result.Success(MapDetail(mod, game?.Name ?? mod.GameSlug));
    }

    public async Task<Result<ModFileResponse>> RegisterFileAsync(
        Guid modId,
        Guid userId,
        bool isModerator,
        RegisterModFileRequest request,
        CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.Include(m => m.Authors).FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null)
        {
            return Result.Failure<ModFileResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var canUpload = isModerator || mod.Authors.Any(a => a.UserId == userId && (a.IsPrimaryOwner || a.CanUploadFiles));
        if (!canUpload)
        {
            return Result.Failure<ModFileResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var file = new ModFile
        {
            ModId = mod.Id,
            DisplayName = request.DisplayName.Trim(),
            FileName = request.FileName.Trim(),
            Version = request.Version.Trim(),
            Category = request.Category,
            Description = request.Description?.Trim(),
            Changelog = request.Changelog?.Trim(),
            StorageKey = request.StorageKey,
            FileSizeBytes = request.FileSizeBytes,
            Sha256Hex = request.Sha256Hex,
            ScanStatus = FileScanStatus.Pending,
            IsPrimary = request.IsPrimary,
            IsActive = true
        };

        dbContext.ModFiles.Add(file);
        mod.CurrentVersion = request.Category == ModFileCategory.Main ? file.Version : mod.CurrentVersion;
        await dbContext.SaveChangesAsync(cancellationToken);

        await outboxWriter.EnqueueAsync(
            new ModFileRegisteredIntegrationEvent(Guid.NewGuid(), clock.UtcNow, mod.Id, file.Id, file.FileName, file.StorageKey, file.Sha256Hex),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "mod.file_added",
            ActorUserId: userId,
            TargetType: "ModFile",
            TargetId: file.Id.ToString(),
            TargetTitle: $"{mod.Title} ({file.Version})",
            Summary: $"Uploaded file '{file.FileName}' v{file.Version} ({file.FileSizeBytes} bytes) to mod '{mod.Title}'."), cancellationToken);

        return Result.Success(MapFile(file));
    }

    public async Task<Result<ModDependencyResponse>> AddDependencyAsync(
        Guid modId,
        Guid userId,
        AddDependencyRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.ModAuthors.AnyAsync(a => a.ModId == modId && a.UserId == userId && (a.IsPrimaryOwner || a.CanEditPage), cancellationToken))
        {
            return Result.Failure<ModDependencyResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var dep = new ModDependency
        {
            ModId = modId,
            RequiredModId = request.RequiredModId,
            ExternalName = request.ExternalName?.Trim(),
            ExternalUrl = request.ExternalUrl?.Trim(),
            Type = request.Type,
            Notes = request.Notes?.Trim()
        };

        dbContext.ModDependencies.Add(dep);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new ModDependencyResponse(dep.Id, dep.RequiredModId, dep.ExternalName, dep.ExternalUrl, dep.Type, dep.Notes));
    }

    public async Task<Result<ModConflictResponse>> AddConflictAsync(
        Guid modId,
        Guid userId,
        AddConflictRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.ModAuthors.AnyAsync(a => a.ModId == modId && a.UserId == userId && (a.IsPrimaryOwner || a.CanEditPage), cancellationToken))
        {
            return Result.Failure<ModConflictResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var conflict = new ModConflict
        {
            ModId = modId,
            ConflictingModId = request.ConflictingModId,
            ExternalName = request.ExternalName?.Trim(),
            Reason = request.Reason.Trim()
        };

        dbContext.ModConflicts.Add(conflict);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new ModConflictResponse(conflict.Id, conflict.ConflictingModId, conflict.ExternalName, conflict.Reason));
    }

    public async Task<Result<ModMediaResponse>> AddMediaAsync(
        Guid modId,
        Guid userId,
        AddMediaRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.ModAuthors.AnyAsync(a => a.ModId == modId && a.UserId == userId && (a.IsPrimaryOwner || a.CanEditPage), cancellationToken))
        {
            return Result.Failure<ModMediaResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var media = new ModMedia
        {
            ModId = modId,
            Url = request.Url.Trim(),
            Caption = request.Caption.Trim(),
            IsVideo = request.IsVideo,
            SortOrder = request.SortOrder
        };

        dbContext.ModMedia.Add(media);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new ModMediaResponse(media.Id, media.Url, media.Caption, media.IsVideo, media.SortOrder));
    }

    public async Task<Result<ModTranslationResponse>> UpsertTranslationAsync(
        Guid modId,
        Guid userId,
        UpsertTranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await dbContext.ModAuthors.AnyAsync(a => a.ModId == modId && a.UserId == userId && (a.IsPrimaryOwner || a.CanEditPage), cancellationToken))
        {
            return Result.Failure<ModTranslationResponse>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));
        }

        var lang = request.Language.Trim().ToLowerInvariant();
        var existing = await dbContext.ModTranslations.FirstOrDefaultAsync(t => t.ModId == modId && t.Language == lang, cancellationToken);
        if (existing is null)
        {
            existing = new ModTranslation { ModId = modId, Language = lang };
            dbContext.ModTranslations.Add(existing);
        }

        existing.Title = request.Title.Trim();
        existing.Summary = request.Summary.Trim();
        existing.DescriptionMarkdown = request.DescriptionMarkdown.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(new ModTranslationResponse(existing.Language, existing.Title, existing.Summary, existing.DescriptionMarkdown));
    }

    public async Task<Result<PagedResponse<AdminModResponse>>> AdminListModsAsync(
        string? query,
        string? gameSlug,
        bool includeDeleted,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = includeDeleted
            ? dbContext.Mods.IgnoreQueryFilters().AsNoTracking()
            : dbContext.Mods.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(gameSlug))
        {
            var normalizedGame = gameSlug.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(m => m.GameSlug == normalizedGame);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(m =>
                m.Title.ToLower().Contains(term)
                || m.Slug.ToLower().Contains(term)
                || m.AuthorNameSnapshot.ToLower().Contains(term));
        }

        var total = await baseQuery.LongCountAsync(cancellationToken);
        var rows = await baseQuery
            .OrderByDescending(m => m.UpdatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(m => new
            {
                m.Id, m.GameId, m.GameSlug, m.Slug, m.Title, m.Summary, m.AuthorNameSnapshot,
                m.ThumbnailUrl, m.CurrentVersion, m.Status, m.IsAdultContent, m.IsPaid,
                m.PriceCents, m.AverageRating, m.ReviewCount, m.IsDeleted, m.TotalDownloads,
                FileCount = m.Files.Count(f => !f.IsDeleted),
                m.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var games = await gameLookup.GetByIdsAsync(rows.Select(r => r.GameId).Distinct().ToArray(), cancellationToken);
        var items = rows.Select(r => new AdminModResponse(
            r.Id, r.GameId, r.GameSlug,
            games.TryGetValue(r.GameId, out var g) ? g.Name : r.GameSlug,
            r.Slug, r.Title, r.Summary, r.AuthorNameSnapshot, r.ThumbnailUrl,
            r.CurrentVersion, r.Status, r.IsAdultContent, r.IsPaid, r.PriceCents,
            r.AverageRating, r.ReviewCount, r.IsDeleted, r.TotalDownloads, r.FileCount, r.UpdatedAtUtc)).ToList();

        return Result.Success(new PagedResponse<AdminModResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<ModDetailResponse>> AdminUpdateModAsync(
        Guid modId,
        AdminUpdateModRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Summary))
        {
            return Result.Failure<ModDetailResponse>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        if (request.IsPaid && request.PriceCents <= 0)
        {
            return Result.Failure<ModDetailResponse>(Error.Validation("mod.invalid_price", "Paid mods must have a positive price."));
        }

        var mod = await dbContext.Mods
            .Include(m => m.Tags)
            .Include(m => m.CompatibleVersions)
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .Include(m => m.Conflicts)
            .Include(m => m.MediaItems)
            .Include(m => m.Translations)
            .FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null)
        {
            return Result.Failure<ModDetailResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var now = clock.UtcNow;
        var prevTitle = mod.Title;
        var prevStatus = mod.Status;
        var prevPrice = mod.PriceCents;
        mod.Title = request.Title.Trim();
        mod.Summary = request.Summary.Trim();
        mod.DescriptionMarkdown = request.DescriptionMarkdown?.Trim() ?? string.Empty;
        mod.ThumbnailUrl = request.ThumbnailUrl?.Trim();
        mod.IsPaid = request.IsPaid;
        mod.PriceCents = request.IsPaid ? request.PriceCents : 0;
        mod.Status = request.Status;
        mod.IsAdultContent = request.IsAdultContent;
        if (request.Status == ModStatus.Published && mod.PublishedAtUtc is null)
        {
            mod.PublishedAtUtc = now;
        }
        mod.Touch(now);

        if (request.Tags is not null)
        {
            dbContext.ModTags.RemoveRange(mod.Tags);
            foreach (var tag in request.Tags.Select(SlugGenerator.Generate).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                mod.Tags.Add(new ModTag { ModId = mod.Id, Slug = tag });
            }
        }

        if (request.CompatibleGameVersions is not null)
        {
            dbContext.ModGameVersions.RemoveRange(mod.CompatibleVersions);
            foreach (var ver in request.CompatibleGameVersions.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                mod.CompatibleVersions.Add(new ModGameVersion { ModId = mod.Id, VersionLabel = ver });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new ModUpdatedIntegrationEvent(Guid.NewGuid(), now, mod.Id, mod.GameSlug, mod.Slug, mod.Title),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "mod.admin_updated",
            TargetType: "Mod",
            TargetId: mod.Id.ToString(),
            TargetTitle: mod.Title,
            Summary: $"Admin updated mod '{prevTitle}' -> '{mod.Title}' (Status: {prevStatus} -> {mod.Status}, PriceCents: {prevPrice} -> {mod.PriceCents})."), cancellationToken);

        var game = await gameLookup.GetByIdAsync(mod.GameId, cancellationToken);
        return Result.Success(MapDetail(mod, game?.Name ?? mod.GameSlug));
    }

    public async Task<Result> AdminDeleteModAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null)
        {
            return Result.Failure(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));
        }

        var now = clock.UtcNow;
        mod.IsDeleted = true;
        mod.Status = ModStatus.Hidden;
        mod.DeletedAtUtc = now;
        mod.Touch(now);

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new ModRemovedIntegrationEvent(Guid.NewGuid(), now, mod.Id, mod.GameSlug, mod.Slug),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Change,
            "mod.deleted",
            TargetType: "Mod",
            TargetId: mod.Id.ToString(),
            TargetTitle: mod.Title,
            Summary: $"Admin soft-deleted mod '{mod.Title}' ({mod.GameSlug}/{mod.Slug})."), cancellationToken);

        return Result.Success();
    }

    public async Task<Result> AdminDeleteModFileAsync(Guid modId, Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = await dbContext.ModFiles.FirstOrDefaultAsync(f => f.Id == fileId && f.ModId == modId, cancellationToken);
        if (file is null)
        {
            return Result.Failure(Error.NotFound("file.not_found", localizer.Get("file.not_found")));
        }

        var now = clock.UtcNow;
        file.IsDeleted = true;
        file.IsActive = false;
        file.DeletedAtUtc = now;
        file.Touch(now);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static ModFileResponse MapFile(ModFile f) =>
        new(f.Id, f.DisplayName, f.FileName, f.Version, f.Category, f.Description, f.Changelog,
            f.FileSizeBytes, f.Sha256Hex, f.ScanStatus, f.DownloadCount, f.UniqueDownloadCount, f.IsPrimary, f.CreatedAtUtc);

    private static ModDetailResponse MapDetail(Mod mod, string gameName) =>
        new(
            mod.Id, mod.GameId, mod.GameSlug, gameName, mod.CategoryId, mod.Slug, mod.Title,
            mod.Summary, mod.DescriptionMarkdown, mod.ChangelogMarkdown, mod.InstallInstructions,
            mod.ThumbnailUrl, mod.PrimaryLanguage, mod.PrimaryAuthorId, mod.AuthorNameSnapshot,
            mod.CurrentVersion, mod.Status, mod.IsAdultContent, mod.AllowComments, mod.AllowBugReports,
            mod.RedistributionPolicy, mod.PermissionsNote, mod.TotalDownloads, mod.UniqueDownloads,
            mod.EndorsementCount, mod.ViewCount,
            mod.Tags.Select(t => t.Slug).ToList(),
            mod.CompatibleVersions.Select(v => v.VersionLabel).ToList(),
            mod.Files.Where(f => f.IsActive && !f.IsDeleted).OrderBy(f => f.Category).ThenByDescending(f => f.CreatedAtUtc).Select(MapFile).ToList(),
            mod.Dependencies.Select(d => new ModDependencyResponse(d.Id, d.RequiredModId, d.ExternalName, d.ExternalUrl, d.Type, d.Notes)).ToList(),
            mod.Conflicts.Select(c => new ModConflictResponse(c.Id, c.ConflictingModId, c.ExternalName, c.Reason)).ToList(),
            mod.MediaItems.OrderBy(m => m.SortOrder).Select(m => new ModMediaResponse(m.Id, m.Url, m.Caption, m.IsVideo, m.SortOrder)).ToList(),
            mod.Translations.Select(t => new ModTranslationResponse(t.Language, t.Title, t.Summary, t.DescriptionMarkdown)).ToList(),
            mod.CreatedAtUtc, mod.UpdatedAtUtc, mod.PublishedAtUtc,
            mod.IsPaid, mod.PriceCents, mod.AverageRating, mod.ReviewCount);
}

public sealed class ModLookupService(
    ModsDbContext dbContext,
    IGameLookupService gameLookup) : IModLookupService
{
    public async Task<ModLookupDto?> GetByIdAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var map = await GetByIdsAsync([modId], cancellationToken);
        return map.TryGetValue(modId, out var dto) ? dto : null;
    }

    public async Task<IReadOnlyDictionary<Guid, ModLookupDto>> GetByIdsAsync(IReadOnlyCollection<Guid> modIds, CancellationToken cancellationToken = default)
    {
        if (modIds.Count == 0) return new Dictionary<Guid, ModLookupDto>();

        var rows = await dbContext.Mods.AsNoTracking()
            .Where(m => modIds.Contains(m.Id))
            .Select(m => new
            {
                Mod = m,
                Tags = m.Tags.Select(t => t.Slug).ToList(),
                Versions = m.CompatibleVersions.Select(v => v.VersionLabel).ToList()
            })
            .ToListAsync(cancellationToken);

        var games = await gameLookup.GetByIdsAsync(rows.Select(r => r.Mod.GameId).Distinct().ToArray(), cancellationToken);
        return rows.ToDictionary(r => r.Mod.Id, r => MapLookup(r.Mod, games, r.Tags, r.Versions));
    }

    public async Task<ModLookupDto?> GetBySlugAsync(string gameSlug, string modSlug, CancellationToken cancellationToken = default)
    {
        var row = await dbContext.Mods.AsNoTracking()
            .Where(m => m.GameSlug == gameSlug.ToLowerInvariant() && m.Slug == modSlug.ToLowerInvariant())
            .Select(m => new
            {
                Mod = m,
                Tags = m.Tags.Select(t => t.Slug).ToList(),
                Versions = m.CompatibleVersions.Select(v => v.VersionLabel).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null) return null;
        var games = await gameLookup.GetByIdsAsync([row.Mod.GameId], cancellationToken);
        return MapLookup(row.Mod, games, row.Tags, row.Versions);
    }

    public async Task<IReadOnlyList<ModLookupDto>> ListAllPublishedForIndexingAsync(CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.Mods.AsNoTracking()
            .Where(m => m.Status == ModStatus.Published)
            .Select(m => new
            {
                Mod = m,
                Tags = m.Tags.Select(t => t.Slug).ToList(),
                Versions = m.CompatibleVersions.Select(v => v.VersionLabel).ToList()
            })
            .ToListAsync(cancellationToken);

        var games = await gameLookup.GetByIdsAsync(rows.Select(r => r.Mod.GameId).Distinct().ToArray(), cancellationToken);
        return rows.Select(r => MapLookup(r.Mod, games, r.Tags, r.Versions)).ToList();
    }

    public async Task<ModFileLookupDto?> GetFileByIdAsync(Guid fileId, CancellationToken cancellationToken = default) =>
        await dbContext.ModFiles.AsNoTracking()
            .Where(f => f.Id == fileId)
            .Select(f => new ModFileLookupDto(f.Id, f.ModId, f.FileName, f.Version, f.Category, f.StorageKey, f.FileSizeBytes, f.Sha256Hex, f.ScanStatus, f.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> IsAuthorOrCoAuthorAsync(Guid modId, Guid userId, string? requiredPermission = null, CancellationToken cancellationToken = default)
    {
        var author = await dbContext.ModAuthors.AsNoTracking()
            .FirstOrDefaultAsync(a => a.ModId == modId && a.UserId == userId, cancellationToken);
        if (author is null) return false;
        if (author.IsPrimaryOwner || string.IsNullOrWhiteSpace(requiredPermission)) return true;

        return requiredPermission switch
        {
            "edit" => author.CanEditPage,
            "upload" => author.CanUploadFiles,
            "bugs" => author.CanManageBugs,
            "stats" => author.CanViewStats,
            _ => false
        };
    }

    public async Task IncrementDownloadCountAsync(Guid modId, Guid fileId, bool isUnique, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        var file = await dbContext.ModFiles.FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);
        if (mod is not null)
        {
            mod.TotalDownloads++;
            if (isUnique) mod.UniqueDownloads++;
        }

        if (file is not null)
        {
            file.DownloadCount++;
            if (isUnique) file.UniqueDownloadCount++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ApplyEndorsementDeltaAsync(Guid modId, int delta, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null) return;
        mod.EndorsementCount = Math.Max(0, mod.EndorsementCount + delta);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateRatingSummaryAsync(Guid modId, double averageRating, int reviewCount, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null) return;
        mod.AverageRating = Math.Round(Math.Clamp(averageRating, 0, 5), 1);
        mod.ReviewCount = Math.Max(0, reviewCount);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetAuthorModIdsAsync(Guid authorUserId, CancellationToken cancellationToken = default) =>
        await dbContext.Mods.AsNoTracking()
            .Where(m => m.PrimaryAuthorId == authorUserId || m.Authors.Any(a => a.UserId == authorUserId))
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ModCompatibilityDto>> GetCompatibilityDataAsync(
        IReadOnlyCollection<Guid> modIds,
        CancellationToken cancellationToken = default)
    {
        if (modIds.Count == 0)
        {
            return [];
        }

        return await dbContext.Mods.AsNoTracking()
            .Where(m => modIds.Contains(m.Id))
            .Select(m => new ModCompatibilityDto(
                m.Id,
                m.Slug,
                m.Title,
                m.GameSlug,
                m.CompatibleVersions.Select(v => v.VersionLabel).ToList(),
                m.Dependencies.Select(d => new ModDependencyLookupDto(d.RequiredModId, d.ExternalName, d.Type, d.Notes)).ToList(),
                m.Conflicts.Select(c => new ModConflictLookupDto(c.ConflictingModId, c.ExternalName, c.Reason)).ToList()))
            .ToListAsync(cancellationToken);
    }

    public async Task UpdateFileScanStatusAsync(
        Guid fileId,
        FileScanStatus status,
        string? storageKey,
        long sizeBytes,
        string? sha256Hex,
        CancellationToken cancellationToken = default)
    {
        var file = await dbContext.ModFiles.FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);
        if (file is null) return;
        file.ScanStatus = status;
        if (!string.IsNullOrWhiteSpace(storageKey)) file.StorageKey = storageKey;
        if (sizeBytes > 0) file.FileSizeBytes = sizeBytes;
        if (!string.IsNullOrWhiteSpace(sha256Hex)) file.Sha256Hex = sha256Hex;
        if (status == FileScanStatus.Infected) file.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetModQuarantineAsync(Guid modId, bool isQuarantined, string? reason, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null) return;
        mod.Status = isQuarantined ? ModStatus.Quarantined : ModStatus.Published;
        mod.QuarantineReason = isQuarantined ? reason : null;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetModPublishedAsync(Guid modId, bool isPublished, CancellationToken cancellationToken = default)
    {
        var mod = await dbContext.Mods.FirstOrDefaultAsync(m => m.Id == modId, cancellationToken);
        if (mod is null) return;
        mod.Status = isPublished ? ModStatus.Published : ModStatus.Hidden;
        if (isPublished && mod.PublishedAtUtc is null) mod.PublishedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddOrUpdateCoAuthorAsync(Guid modId, Guid userId, bool canEditPage, bool canUploadFiles, bool canManageBugs, bool canViewStats, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.ModAuthors.FirstOrDefaultAsync(a => a.ModId == modId && a.UserId == userId, cancellationToken);
        if (existing is null)
        {
            existing = new ModAuthor { ModId = modId, UserId = userId, IsPrimaryOwner = false };
            dbContext.ModAuthors.Add(existing);
        }

        existing.CanEditPage = canEditPage;
        existing.CanUploadFiles = canUploadFiles;
        existing.CanManageBugs = canManageBugs;
        existing.CanViewStats = canViewStats;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveCoAuthorAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.ModAuthors.FirstOrDefaultAsync(a => a.ModId == modId && a.UserId == userId && !a.IsPrimaryOwner, cancellationToken);
        if (existing is null) return;
        dbContext.ModAuthors.Remove(existing);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static ModLookupDto MapLookup(Mod mod, IReadOnlyDictionary<Guid, GameLookupDto> games, IReadOnlyList<string> tags, IReadOnlyList<string> versions) =>
        new(
            mod.Id, mod.GameId, mod.GameSlug, games.TryGetValue(mod.GameId, out var g) ? g.Name : mod.GameSlug,
            mod.CategoryId, mod.Slug, mod.Title, mod.Summary, mod.PrimaryAuthorId, mod.AuthorNameSnapshot,
            mod.IsAdultContent, mod.Status == ModStatus.Published, mod.Status == ModStatus.Quarantined,
            mod.ThumbnailUrl, mod.TotalDownloads, mod.UniqueDownloads, mod.EndorsementCount,
            mod.UpdatedAtUtc, tags, versions,
            mod.IsPaid, mod.PriceCents, mod.AverageRating, mod.ReviewCount, mod.IsDeleted);
}
