using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.CreatorStudio;

public sealed class CoAuthorInvite : Entity
{
    public Guid ModId { get; set; }
    public Guid InviterUserId { get; set; }
    public Guid InviteeUserId { get; set; }
    public bool CanEditPage { get; set; } = true;
    public bool CanUploadFiles { get; set; } = true;
    public bool CanManageBugs { get; set; } = true;
    public bool CanViewStats { get; set; } = true;
    public bool IsAccepted { get; set; }
}

public sealed class ScheduledPublication : Entity
{
    public Guid ModId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset PublishAtUtc { get; set; }
    public bool IsExecuted { get; set; }
}

public sealed class StudioDbContext(DbContextOptions<StudioDbContext> options) : DbContext(options)
{
    public DbSet<CoAuthorInvite> CoAuthorInvites => Set<CoAuthorInvite>();
    public DbSet<ScheduledPublication> ScheduledPublications => Set<ScheduledPublication>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Studio);

        modelBuilder.Entity<CoAuthorInvite>(e =>
        {
            e.ToTable("co_author_invites");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ModId, x.InviteeUserId });
        });

        modelBuilder.Entity<ScheduledPublication>(e =>
        {
            e.ToTable("scheduled_publications");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.IsExecuted, x.PublishAtUtc });
        });
    }
}

public sealed record InviteCoAuthorRequest(Guid InviteeUserId, bool CanEditPage, bool CanUploadFiles, bool CanManageBugs, bool CanViewStats);
public sealed record SchedulePublicationRequest(DateTimeOffset PublishAtUtc);
public sealed record ModAnalyticsResponse(
    Guid ModId,
    string Title,
    long TotalDownloads,
    long UniqueDownloads,
    long EndorsementCount,
    IReadOnlyList<DailyDownloadStatDto> DailyDownloads);

public interface ICreatorStudioService
{
    Task<Result<CoAuthorInvite>> InviteCoAuthorAsync(Guid modId, Guid ownerId, InviteCoAuthorRequest request, CancellationToken cancellationToken = default);
    Task<Result> AcceptInviteAsync(Guid inviteId, Guid userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<CoAuthorInvite>>> ListInvitesForModAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default);
    Task<Result<ScheduledPublication>> SchedulePublicationAsync(Guid modId, Guid userId, SchedulePublicationRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModAnalyticsResponse>> GetModAnalyticsAsync(Guid modId, Guid userId, int days, CancellationToken cancellationToken = default);
    Task<int> ExecuteDuePublicationsAsync(CancellationToken cancellationToken = default);
}

public sealed class CreatorStudioService(
    StudioDbContext dbContext,
    IModLookupService modLookup,
    IDownloadHistoryLookup downloadHistory,
    IClock clock) : ICreatorStudioService
{
    public async Task<Result<CoAuthorInvite>> InviteCoAuthorAsync(Guid modId, Guid ownerId, InviteCoAuthorRequest request, CancellationToken cancellationToken = default)
    {
        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null) return Result.Failure<CoAuthorInvite>(Error.NotFound("mod.not_found", "Mod not found."));
        if (mod.PrimaryAuthorId != ownerId) return Result.Failure<CoAuthorInvite>(Error.Forbidden("mod.forbidden", "Only the primary owner can manage team members."));

        var invite = new CoAuthorInvite
        {
            ModId = modId,
            InviterUserId = ownerId,
            InviteeUserId = request.InviteeUserId,
            CanEditPage = request.CanEditPage,
            CanUploadFiles = request.CanUploadFiles,
            CanManageBugs = request.CanManageBugs,
            CanViewStats = request.CanViewStats
        };

        dbContext.CoAuthorInvites.Add(invite);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(invite);
    }

    public async Task<Result> AcceptInviteAsync(Guid inviteId, Guid userId, CancellationToken cancellationToken = default)
    {
        var invite = await dbContext.CoAuthorInvites.FirstOrDefaultAsync(i => i.Id == inviteId && i.InviteeUserId == userId, cancellationToken);
        if (invite is null) return Result.Failure(Error.NotFound("invite.not_found", "Invitation not found."));

        invite.IsAccepted = true;
        await dbContext.SaveChangesAsync(cancellationToken);
        await modLookup.AddOrUpdateCoAuthorAsync(
            invite.ModId, userId, invite.CanEditPage, invite.CanUploadFiles, invite.CanManageBugs, invite.CanViewStats, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<CoAuthorInvite>>> ListInvitesForModAsync(Guid modId, Guid userId, CancellationToken cancellationToken = default)
    {
        var hasAccess = await modLookup.IsAuthorOrCoAuthorAsync(modId, userId, cancellationToken: cancellationToken);
        if (!hasAccess) return Result.Failure<IReadOnlyList<CoAuthorInvite>>(Error.Forbidden("mod.forbidden", "Forbidden."));

        var items = await dbContext.CoAuthorInvites.AsNoTracking()
            .Where(i => i.ModId == modId)
            .OrderByDescending(i => i.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<CoAuthorInvite>>(items);
    }

    public async Task<Result<ScheduledPublication>> SchedulePublicationAsync(Guid modId, Guid userId, SchedulePublicationRequest request, CancellationToken cancellationToken = default)
    {
        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null) return Result.Failure<ScheduledPublication>(Error.NotFound("mod.not_found", "Mod not found."));
        if (mod.PrimaryAuthorId != userId) return Result.Failure<ScheduledPublication>(Error.Forbidden("mod.forbidden", "Forbidden."));
        if (request.PublishAtUtc <= clock.UtcNow)
        {
            return Result.Failure<ScheduledPublication>(Error.Validation("validation.failed", "Publish time must be in the future."));
        }

        var scheduled = new ScheduledPublication
        {
            ModId = modId,
            RequestedByUserId = userId,
            PublishAtUtc = request.PublishAtUtc
        };
        dbContext.ScheduledPublications.Add(scheduled);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(scheduled);
    }

    public async Task<Result<ModAnalyticsResponse>> GetModAnalyticsAsync(Guid modId, Guid userId, int days, CancellationToken cancellationToken = default)
    {
        var canView = await modLookup.IsAuthorOrCoAuthorAsync(modId, userId, "stats", cancellationToken);
        if (!canView) return Result.Failure<ModAnalyticsResponse>(Error.Forbidden("mod.forbidden", "Forbidden."));

        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null) return Result.Failure<ModAnalyticsResponse>(Error.NotFound("mod.not_found", "Mod not found."));

        var daily = await downloadHistory.GetDailyStatsForModAsync(modId, days, cancellationToken);
        return Result.Success(new ModAnalyticsResponse(mod.Id, mod.Title, mod.TotalDownloads, mod.UniqueDownloads, mod.EndorsementCount, daily));
    }

    public async Task<int> ExecuteDuePublicationsAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var due = await dbContext.ScheduledPublications
            .Where(s => !s.IsExecuted && s.PublishAtUtc <= now)
            .ToListAsync(cancellationToken);

        foreach (var item in due)
        {
            await modLookup.SetModPublishedAsync(item.ModId, true, cancellationToken);
            item.IsExecuted = true;
        }

        if (due.Count > 0) await dbContext.SaveChangesAsync(cancellationToken);
        return due.Count;
    }
}

public static class CreatorStudioModuleExtensions
{
    public static IServiceCollection AddCreatorStudioModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<StudioDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Studio));
        services.AddScoped<ICreatorStudioService, CreatorStudioService>();
        return services;
    }

    public static RouteGroupBuilder MapCreatorStudioEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var studio = api.MapGroup("/studio").WithTags("Creator Studio").RequireAuthorization();

        studio.MapGet("/mods/{modId:guid}/analytics", async (Guid modId, int? days, ICurrentUser user, ICreatorStudioService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetModAnalyticsAsync(modId, user.UserId.Value, days ?? 30, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        studio.MapGet("/mods/{modId:guid}/team", async (Guid modId, ICurrentUser user, ICreatorStudioService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListInvitesForModAsync(modId, user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        studio.MapPost("/mods/{modId:guid}/team/invites", async (Guid modId, InviteCoAuthorRequest request, ICurrentUser user, ICreatorStudioService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.InviteCoAuthorAsync(modId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/studio/mods/{modId}/team", result.Value) : mapResult(result);
        });

        studio.MapPost("/team/invites/{inviteId:guid}/accept", async (Guid inviteId, ICurrentUser user, ICreatorStudioService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AcceptInviteAsync(inviteId, user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(new { accepted = true }) : mapResult(result);
        });

        studio.MapPost("/mods/{modId:guid}/schedule", async (Guid modId, SchedulePublicationRequest request, ICurrentUser user, ICreatorStudioService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.SchedulePublicationAsync(modId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/studio/mods/{modId}/schedule", result.Value) : mapResult(result);
        });

        return api;
    }
}
