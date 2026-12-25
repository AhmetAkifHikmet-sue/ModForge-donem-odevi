using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Community;

public enum BugStatus { Open = 1, Investigating = 2, Fixed = 3, WontFix = 4, Duplicate = 5 }

public sealed class ModEndorsement : Entity
{
    public Guid ModId { get; set; }
    public Guid UserId { get; set; }
}

public sealed class ModComment : Entity
{
    public Guid ModId { get; set; }
    public Guid UserId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public Guid? ParentCommentId { get; set; }
    public string Body { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public bool IsLocked { get; set; }
    public bool IsAuthorBadge { get; set; }
    public int? Rating { get; set; }
}

public sealed class BugReport : Entity
{
    public Guid ModId { get; set; }
    public Guid ReporterUserId { get; set; }
    public string ReporterNameSnapshot { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? GameVersion { get; set; }
    public string? ModVersion { get; set; }
    public BugStatus Status { get; set; } = BugStatus.Open;
    public ICollection<BugComment> Comments { get; set; } = [];
}

public sealed class BugComment : Entity
{
    public Guid BugReportId { get; set; }
    public Guid UserId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}

public sealed class UserScreenshot : Entity
{
    public Guid ModId { get; set; }
    public Guid UserId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
}

public sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options) : DbContext(options)
{
    public DbSet<ModEndorsement> Endorsements => Set<ModEndorsement>();
    public DbSet<ModComment> Comments => Set<ModComment>();
    public DbSet<BugReport> BugReports => Set<BugReport>();
    public DbSet<BugComment> BugComments => Set<BugComment>();
    public DbSet<UserScreenshot> Screenshots => Set<UserScreenshot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Community);

        modelBuilder.Entity<ModEndorsement>(e =>
        {
            e.ToTable("mod_endorsements");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ModId, x.UserId }).IsUnique();
        });

        modelBuilder.Entity<ModComment>(e =>
        {
            e.ToTable("mod_comments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            e.HasIndex(x => new { x.ModId, x.CreatedAtUtc });
        });

        modelBuilder.Entity<BugReport>(e =>
        {
            e.ToTable("bug_reports");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.ModId, x.Status });
            e.HasMany(x => x.Comments).WithOne().HasForeignKey(c => c.BugReportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BugComment>().ToTable("bug_comments").HasKey(x => x.Id);
        modelBuilder.Entity<UserScreenshot>().ToTable("user_screenshots").HasKey(x => x.Id);
    }
}

public sealed record AddCommentRequest(Guid? ParentCommentId, string Body, int? Rating = null);
public sealed record CreateBugReportRequest(string Title, string Description, string? GameVersion, string? ModVersion);
public sealed record UpdateBugStatusRequest(BugStatus Status);
public sealed record AddBugCommentRequest(string Body);
public sealed record AddScreenshotRequest(string ImageUrl, string Caption);
public sealed record EndorseResponse(bool IsEndorsed, long EndorsementCount);
public sealed record ModCommentDto(
    Guid Id,
    Guid ModId,
    Guid UserId,
    string AuthorNameSnapshot,
    Guid? ParentCommentId,
    string Body,
    int? Rating,
    bool IsPinned,
    bool IsLocked,
    bool IsAuthorBadge,
    bool IsVerifiedDownload,
    DateTimeOffset CreatedAtUtc);
public sealed record RatingBreakdownResponse(
    double AverageRating,
    int ReviewCount,
    int Star5,
    int Star4,
    int Star3,
    int Star2,
    int Star1);

public interface ICommunityService
{
    Task<Result<EndorseResponse>> ToggleEndorsementAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<ModCommentDto>>> ListCommentsAsync(Guid modId, CancellationToken cancellationToken = default);
    Task<Result<ModCommentDto>> AddCommentAsync(Guid modId, Guid userId, AddCommentRequest request, CancellationToken cancellationToken = default);
    Task<Result<RatingBreakdownResponse>> GetRatingBreakdownAsync(Guid modId, CancellationToken cancellationToken = default);
    Task<Result<ModComment>> TogglePinCommentAsync(Guid commentId, Guid userId, bool isModerator, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<BugReport>>> ListBugsAsync(Guid modId, BugStatus? status, CancellationToken cancellationToken = default);
    Task<Result<BugReport>> CreateBugAsync(Guid modId, Guid userId, CreateBugReportRequest request, CancellationToken cancellationToken = default);
    Task<Result<BugReport>> UpdateBugStatusAsync(Guid bugId, Guid userId, bool isModerator, UpdateBugStatusRequest request, CancellationToken cancellationToken = default);
    Task<Result<BugComment>> AddBugCommentAsync(Guid bugId, Guid userId, AddBugCommentRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<UserScreenshot>>> ListScreenshotsAsync(Guid modId, CancellationToken cancellationToken = default);
    Task<Result<UserScreenshot>> AddScreenshotAsync(Guid modId, Guid userId, AddScreenshotRequest request, CancellationToken cancellationToken = default);
}

public sealed class CommunityService(
    CommunityDbContext dbContext,
    IModLookupService modLookup,
    IDownloadHistoryLookup downloadHistory,
    IUserDirectoryService userDirectory,
    ILocalizer localizer) : ICommunityService
{
    public async Task<Result<EndorseResponse>> ToggleEndorsementAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default)
    {
        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null) return Result.Failure<EndorseResponse>(Error.NotFound("mod.not_found", localizer.Get("mod.not_found")));

        var existing = await dbContext.Endorsements.FirstOrDefaultAsync(e => e.ModId == modId && e.UserId == userId, cancellationToken);
        if (existing is not null)
        {
            dbContext.Endorsements.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
            await modLookup.ApplyEndorsementDeltaAsync(modId, -1, cancellationToken);
            return Result.Success(new EndorseResponse(false, Math.Max(0, mod.EndorsementCount - 1)));
        }

        var hasDownloaded = await downloadHistory.HasUserDownloadedModAsync(userId, modId, cancellationToken);
        if (!hasDownloaded)
        {
            return Result.Failure<EndorseResponse>(Error.Validation("community.download_required", localizer.Get("community.download_required")));
        }

        dbContext.Endorsements.Add(new ModEndorsement { ModId = modId, UserId = userId });
        await dbContext.SaveChangesAsync(cancellationToken);
        await modLookup.ApplyEndorsementDeltaAsync(modId, 1, cancellationToken);
        return Result.Success(new EndorseResponse(true, mod.EndorsementCount + 1));
    }

    public async Task<Result<IReadOnlyList<ModCommentDto>>> ListCommentsAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var comments = await dbContext.Comments.AsNoTracking()
            .Where(c => c.ModId == modId)
            .OrderByDescending(c => c.IsPinned)
            .ThenBy(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        if (comments.Count == 0)
        {
            return Result.Success<IReadOnlyList<ModCommentDto>>([]);
        }

        var userIds = comments.Select(c => c.UserId).Distinct().ToArray();
        var verifiedUsers = await downloadHistory.GetUsersWhoDownloadedModAsync(modId, userIds, cancellationToken);
        var dtos = comments
            .Select(c => MapCommentDto(c, verifiedUsers.Contains(c.UserId)))
            .ToList();

        return Result.Success<IReadOnlyList<ModCommentDto>>(dtos);
    }

    public async Task<Result<ModCommentDto>> AddCommentAsync(Guid modId, Guid userId, AddCommentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Body))
        {
            return Result.Failure<ModCommentDto>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        if (request.Rating.HasValue)
        {
            if (request.ParentCommentId is not null)
            {
                return Result.Failure<ModCommentDto>(Error.Validation("community.rating_reply_forbidden", "Star ratings are only allowed on top-level comments."));
            }

            if (request.Rating.Value is < 1 or > 5)
            {
                return Result.Failure<ModCommentDto>(Error.Validation("community.rating_invalid", "Star rating must be between 1 and 5."));
            }
        }

        var user = await userDirectory.GetSummaryAsync(userId, cancellationToken);
        var isAuthor = await modLookup.IsAuthorOrCoAuthorAsync(modId, userId, cancellationToken: cancellationToken);
        var comment = new ModComment
        {
            ModId = modId,
            UserId = userId,
            AuthorNameSnapshot = user?.DisplayName ?? "User",
            ParentCommentId = request.ParentCommentId,
            Body = request.Body.Trim(),
            IsAuthorBadge = isAuthor,
            Rating = request.ParentCommentId is null ? request.Rating : null
        };

        dbContext.Comments.Add(comment);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (comment.Rating.HasValue)
        {
            var ratings = await dbContext.Comments
                .AsNoTracking()
                .Where(c => c.ModId == modId && c.ParentCommentId == null && c.Rating != null)
                .Select(c => c.Rating!.Value)
                .ToListAsync(cancellationToken);

            if (ratings.Count > 0)
            {
                await modLookup.UpdateRatingSummaryAsync(modId, Math.Round(ratings.Average(), 1), ratings.Count, cancellationToken);
            }
        }

        var isVerifiedDownload = await downloadHistory.HasUserDownloadedModAsync(userId, modId, cancellationToken);
        return Result.Success(MapCommentDto(comment, isVerifiedDownload));
    }

    public async Task<Result<RatingBreakdownResponse>> GetRatingBreakdownAsync(
        Guid modId,
        CancellationToken cancellationToken = default)
    {
        var grouped = await dbContext.Comments.AsNoTracking()
            .Where(c => c.ModId == modId && c.ParentCommentId == null && c.Rating != null)
            .GroupBy(c => c.Rating!.Value)
            .Select(g => new { Rating = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return Result.Success(BuildRatingBreakdown(grouped.Select(g => (g.Rating, g.Count))));
    }

    public static RatingBreakdownResponse BuildRatingBreakdown(IEnumerable<(int Rating, int Count)> buckets)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var star1 = 0;
        var star2 = 0;
        var star3 = 0;
        var star4 = 0;
        var star5 = 0;
        long weightedSum = 0;

        foreach (var (rating, count) in buckets)
        {
            if (count <= 0)
            {
                continue;
            }

            switch (rating)
            {
                case 5: star5 += count; break;
                case 4: star4 += count; break;
                case 3: star3 += count; break;
                case 2: star2 += count; break;
                case 1: star1 += count; break;
                default: continue;
            }

            weightedSum += (long)rating * count;
        }

        var reviewCount = star1 + star2 + star3 + star4 + star5;
        var averageRating = reviewCount == 0 ? 0.0 : Math.Round((double)weightedSum / reviewCount, 1);
        return new RatingBreakdownResponse(averageRating, reviewCount, star5, star4, star3, star2, star1);
    }

    private static ModCommentDto MapCommentDto(ModComment comment, bool isVerifiedDownload) =>
        new(
            comment.Id,
            comment.ModId,
            comment.UserId,
            comment.AuthorNameSnapshot,
            comment.ParentCommentId,
            comment.Body,
            comment.Rating,
            comment.IsPinned,
            comment.IsLocked,
            comment.IsAuthorBadge,
            isVerifiedDownload,
            comment.CreatedAtUtc);

    public async Task<Result<ModComment>> TogglePinCommentAsync(Guid commentId, Guid userId, bool isModerator, CancellationToken cancellationToken = default)
    {
        var comment = await dbContext.Comments.FirstOrDefaultAsync(c => c.Id == commentId, cancellationToken);
        if (comment is null) return Result.Failure<ModComment>(Error.NotFound("comment.not_found", "Comment not found."));

        var canPin = isModerator || await modLookup.IsAuthorOrCoAuthorAsync(comment.ModId, userId, "edit", cancellationToken);
        if (!canPin) return Result.Failure<ModComment>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));

        comment.IsPinned = !comment.IsPinned;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(comment);
    }

    public async Task<Result<IReadOnlyList<BugReport>>> ListBugsAsync(Guid modId, BugStatus? status, CancellationToken cancellationToken = default)
    {
        var query = dbContext.BugReports.AsNoTracking().Include(b => b.Comments).Where(b => b.ModId == modId);
        if (status.HasValue) query = query.Where(b => b.Status == status.Value);
        var items = await query.OrderByDescending(b => b.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<BugReport>>(items);
    }

    public async Task<Result<BugReport>> CreateBugAsync(Guid modId, Guid userId, CreateBugReportRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description))
        {
            return Result.Failure<BugReport>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var user = await userDirectory.GetSummaryAsync(userId, cancellationToken);
        var bug = new BugReport
        {
            ModId = modId,
            ReporterUserId = userId,
            ReporterNameSnapshot = user?.DisplayName ?? "User",
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            GameVersion = request.GameVersion?.Trim(),
            ModVersion = request.ModVersion?.Trim()
        };

        dbContext.BugReports.Add(bug);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(bug);
    }

    public async Task<Result<BugReport>> UpdateBugStatusAsync(Guid bugId, Guid userId, bool isModerator, UpdateBugStatusRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Status))
        {
            return Result.Failure<BugReport>(Error.Validation("bug.invalid_status", "Invalid bug status."));
        }

        var bug = await dbContext.BugReports.FirstOrDefaultAsync(b => b.Id == bugId, cancellationToken);
        if (bug is null) return Result.Failure<BugReport>(Error.NotFound("bug.not_found", "Bug report not found."));

        var canManage = isModerator || await modLookup.IsAuthorOrCoAuthorAsync(bug.ModId, userId, "bugs", cancellationToken);
        if (!canManage) return Result.Failure<BugReport>(Error.Forbidden("mod.forbidden", localizer.Get("mod.forbidden")));

        bug.Status = request.Status;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(bug);
    }

    public async Task<Result<BugComment>> AddBugCommentAsync(Guid bugId, Guid userId, AddBugCommentRequest request, CancellationToken cancellationToken = default)
    {
        var exists = await dbContext.BugReports.AnyAsync(b => b.Id == bugId, cancellationToken);
        if (!exists) return Result.Failure<BugComment>(Error.NotFound("bug.not_found", "Bug report not found."));

        var user = await userDirectory.GetSummaryAsync(userId, cancellationToken);
        var comment = new BugComment
        {
            BugReportId = bugId,
            UserId = userId,
            AuthorNameSnapshot = user?.DisplayName ?? "User",
            Body = request.Body.Trim()
        };

        dbContext.BugComments.Add(comment);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(comment);
    }

    public async Task<Result<IReadOnlyList<UserScreenshot>>> ListScreenshotsAsync(Guid modId, CancellationToken cancellationToken = default)
    {
        var items = await dbContext.Screenshots.AsNoTracking().Where(s => s.ModId == modId).OrderByDescending(s => s.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<UserScreenshot>>(items);
    }

    public async Task<Result<UserScreenshot>> AddScreenshotAsync(Guid modId, Guid userId, AddScreenshotRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ImageUrl)
            || !Uri.TryCreate(request.ImageUrl.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Result.Failure<UserScreenshot>(Error.Validation("validation.failed", localizer.Get("validation.failed")));
        }

        var user = await userDirectory.GetSummaryAsync(userId, cancellationToken);
        var shot = new UserScreenshot
        {
            ModId = modId,
            UserId = userId,
            AuthorNameSnapshot = user?.DisplayName ?? "User",
            ImageUrl = uri.ToString(),
            Caption = request.Caption?.Trim() ?? string.Empty
        };
        dbContext.Screenshots.Add(shot);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(shot);
    }
}

public static class CommunityModuleExtensions
{
    public static IServiceCollection AddCommunityModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<CommunityDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Community));
        services.AddScoped<ICommunityService, CommunityService>();
        return services;
    }

    public static RouteGroupBuilder MapCommunityEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var community = api.MapGroup("/mods/{modId:guid}").WithTags("Community");

        community.MapPost("/endorse", async (Guid modId, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ToggleEndorsementAsync(modId, user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        community.MapGet("/comments", async (Guid modId, ICommunityService service, CancellationToken ct) =>
        {
            var result = await service.ListCommentsAsync(modId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        community.MapGet("/rating-breakdown", async (Guid modId, ICommunityService service, CancellationToken ct) =>
        {
            var result = await service.GetRatingBreakdownAsync(modId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        community.MapPost("/comments", async (Guid modId, AddCommentRequest request, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AddCommentAsync(modId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{modId}/comments", result.Value) : mapResult(result);
        }).RequireAuthorization();

        api.MapPost("/comments/{commentId:guid}/pin", async (Guid commentId, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var isMod = user.IsInRole(ModRoles.Moderator) || user.IsInRole(ModRoles.Admin);
            var result = await service.TogglePinCommentAsync(commentId, user.UserId.Value, isMod, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Community").RequireAuthorization();

        community.MapGet("/bugs", async (Guid modId, BugStatus? status, ICommunityService service, CancellationToken ct) =>
        {
            var result = await service.ListBugsAsync(modId, status, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        community.MapPost("/bugs", async (Guid modId, CreateBugReportRequest request, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.CreateBugAsync(modId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{modId}/bugs", result.Value) : mapResult(result);
        }).RequireAuthorization();

        api.MapPatch("/bugs/{bugId:guid}/status", async (Guid bugId, UpdateBugStatusRequest request, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var isMod = user.IsInRole(ModRoles.Moderator) || user.IsInRole(ModRoles.Admin);
            var result = await service.UpdateBugStatusAsync(bugId, user.UserId.Value, isMod, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Community").RequireAuthorization();

        api.MapPost("/bugs/{bugId:guid}/comments", async (Guid bugId, AddBugCommentRequest request, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AddBugCommentAsync(bugId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/bugs/{bugId}/comments", result.Value) : mapResult(result);
        }).WithTags("Community").RequireAuthorization();

        community.MapGet("/screenshots", async (Guid modId, ICommunityService service, CancellationToken ct) =>
        {
            var result = await service.ListScreenshotsAsync(modId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        community.MapPost("/screenshots", async (Guid modId, AddScreenshotRequest request, ICurrentUser user, ICommunityService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AddScreenshotAsync(modId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{modId}/screenshots", result.Value) : mapResult(result);
        }).RequireAuthorization();

        return api;
    }
}
