using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Moderation;

public enum ReportTargetType { Mod = 1, Comment = 2, ForumTopic = 3, ForumPost = 4, User = 5, Collection = 6 }
public enum ReportStatus { Open = 1, Reviewing = 2, Resolved = 3, Dismissed = 4 }
public enum DmcaStatus { Received = 1, UnderReview = 2, TakedownApplied = 3, Rejected = 4 }
public enum SanctionType { Warning = 1, TempBan = 2, PermanentBan = 3 }

public sealed class ModerationReport : Entity
{
    public ReportTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public Guid ReporterUserId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Details { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Open;
    public Guid? ResolvedByUserId { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
}

public sealed class AuditLogEntry : Entity
{
    public Guid ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
}

public sealed class DmcaClaim : Entity
{
    public Guid? ModId { get; set; }
    public string ClaimantName { get; set; } = string.Empty;
    public string ClaimantEmail { get; set; } = string.Empty;
    public string EvidenceUrl { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DmcaStatus Status { get; set; } = DmcaStatus.Received;
    public Guid? HandledByUserId { get; set; }
    public string? ResolutionNote { get; set; }
}

public sealed class UserSanction : Entity
{
    public Guid TargetUserId { get; set; }
    public Guid IssuedByUserId { get; set; }
    public SanctionType Type { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ModerationDbContext(DbContextOptions<ModerationDbContext> options) : DbContext(options)
{
    public DbSet<ModerationReport> Reports => Set<ModerationReport>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();
    public DbSet<DmcaClaim> DmcaClaims => Set<DmcaClaim>();
    public DbSet<UserSanction> Sanctions => Set<UserSanction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Moderation);

        modelBuilder.Entity<ModerationReport>(e =>
        {
            e.ToTable("moderation_reports");
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        });

        modelBuilder.Entity<AuditLogEntry>(e =>
        {
            e.ToTable("audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<DmcaClaim>(e =>
        {
            e.ToTable("dmca_claims");
            e.HasKey(x => x.Id);
            e.Property(x => x.ClaimantName).HasMaxLength(200).IsRequired();
            e.Property(x => x.ClaimantEmail).HasMaxLength(320).IsRequired();
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<UserSanction>(e =>
        {
            e.ToTable("user_sanctions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TargetUserId);
        });
    }
}

public sealed record CreateReportRequest(ReportTargetType TargetType, Guid TargetId, string Reason, string? Details);
public sealed record ResolveReportRequest(ReportStatus Status, string ResolutionNote, bool QuarantineTargetMod = false);
public sealed record CreateDmcaRequest(Guid? ModId, string ClaimantName, string ClaimantEmail, string EvidenceUrl, string Description);
public sealed record HandleDmcaRequest(DmcaStatus Status, string ResolutionNote, bool ApplyTakedown);
public sealed record IssueSanctionRequest(Guid TargetUserId, SanctionType Type, string Reason, DateTimeOffset? ExpiresAtUtc);

public interface IModerationService
{
    Task<Result<ModerationReport>> CreateReportAsync(Guid reporterUserId, CreateReportRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<ModerationReport>>> ListReportsAsync(ReportStatus? status, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ModerationReport>> ResolveReportAsync(Guid reportId, Guid moderatorId, ResolveReportRequest request, CancellationToken cancellationToken = default);
    Task<Result> SetModQuarantineAsync(Guid modId, Guid moderatorId, bool isQuarantined, string reason, CancellationToken cancellationToken = default);
    Task<Result<DmcaClaim>> SubmitDmcaAsync(CreateDmcaRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DmcaClaim>>> ListDmcaAsync(CancellationToken cancellationToken = default);
    Task<Result<DmcaClaim>> HandleDmcaAsync(Guid claimId, Guid moderatorId, HandleDmcaRequest request, CancellationToken cancellationToken = default);
    Task<Result<UserSanction>> IssueSanctionAsync(Guid moderatorId, IssueSanctionRequest request, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<AuditLogEntry>>> ListAuditLogsAsync(PagedRequest paging, CancellationToken cancellationToken = default);
}

public sealed class ModerationService(
    ModerationDbContext dbContext,
    IModLookupService modLookup,
    IUserDirectoryService userDirectory,
    IClock clock,
    IActivityAuditService? activityAudit = null) : IModerationService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    public async Task<Result<ModerationReport>> CreateReportAsync(Guid reporterUserId, CreateReportRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<ModerationReport>(Error.Validation("validation.failed", "Report reason is required."));
        }

        var report = new ModerationReport
        {
            TargetType = request.TargetType,
            TargetId = request.TargetId,
            ReporterUserId = reporterUserId,
            Reason = request.Reason.Trim(),
            Details = request.Details?.Trim()
        };

        dbContext.Reports.Add(report);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(report);
    }

    public async Task<Result<PagedResponse<ModerationReport>>> ListReportsAsync(ReportStatus? status, PagedRequest paging, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Reports.AsNoTracking();
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(r => r.CreatedAtUtc).Skip(paging.Skip).Take(paging.NormalizedPageSize).ToListAsync(cancellationToken);
        return Result.Success(new PagedResponse<ModerationReport>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<ModerationReport>> ResolveReportAsync(Guid reportId, Guid moderatorId, ResolveReportRequest request, CancellationToken cancellationToken = default)
    {
        var report = await dbContext.Reports.FirstOrDefaultAsync(r => r.Id == reportId, cancellationToken);
        if (report is null) return Result.Failure<ModerationReport>(Error.NotFound("report.not_found", "Report not found."));

        report.Status = request.Status;
        report.ResolvedByUserId = moderatorId;
        report.ResolutionNote = request.ResolutionNote.Trim();
        report.ResolvedAtUtc = clock.UtcNow;

        if (request.QuarantineTargetMod && report.TargetType == ReportTargetType.Mod)
        {
            await modLookup.SetModQuarantineAsync(report.TargetId, true, request.ResolutionNote, cancellationToken);
        }

        AddAudit(moderatorId, "report.resolved", report.TargetType.ToString(), report.TargetId.ToString(), $"Report resolved as {request.Status}: {request.ResolutionNote}");
        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Moderation,
            "report.resolved",
            ActorUserId: moderatorId,
            TargetType: report.TargetType.ToString(),
            TargetId: report.TargetId.ToString(),
            Summary: $"Report resolved as {request.Status} (Quarantine={request.QuarantineTargetMod}): {request.ResolutionNote}"), cancellationToken);
        return Result.Success(report);
    }

    public async Task<Result> SetModQuarantineAsync(Guid modId, Guid moderatorId, bool isQuarantined, string reason, CancellationToken cancellationToken = default)
    {
        await modLookup.SetModQuarantineAsync(modId, isQuarantined, reason, cancellationToken);
        AddAudit(moderatorId, isQuarantined ? "mod.quarantined" : "mod.restored", "Mod", modId.ToString(), reason);
        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Moderation,
            isQuarantined ? "mod.quarantined" : "mod.restored",
            ActorUserId: moderatorId,
            TargetType: "Mod",
            TargetId: modId.ToString(),
            Summary: reason), cancellationToken);
        return Result.Success();
    }

    public async Task<Result<DmcaClaim>> SubmitDmcaAsync(CreateDmcaRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.ClaimantEmail) || string.IsNullOrWhiteSpace(request.Description))
        {
            return Result.Failure<DmcaClaim>(Error.Validation("validation.failed", "Claimant email and description are required."));
        }

        var claim = new DmcaClaim
        {
            ModId = request.ModId,
            ClaimantName = request.ClaimantName.Trim(),
            ClaimantEmail = request.ClaimantEmail.Trim(),
            EvidenceUrl = request.EvidenceUrl.Trim(),
            Description = request.Description.Trim()
        };

        dbContext.DmcaClaims.Add(claim);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(claim);
    }

    public async Task<Result<IReadOnlyList<DmcaClaim>>> ListDmcaAsync(CancellationToken cancellationToken = default)
    {
        var items = await dbContext.DmcaClaims.AsNoTracking().OrderByDescending(c => c.CreatedAtUtc).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DmcaClaim>>(items);
    }

    public async Task<Result<DmcaClaim>> HandleDmcaAsync(Guid claimId, Guid moderatorId, HandleDmcaRequest request, CancellationToken cancellationToken = default)
    {
        var claim = await dbContext.DmcaClaims.FirstOrDefaultAsync(c => c.Id == claimId, cancellationToken);
        if (claim is null) return Result.Failure<DmcaClaim>(Error.NotFound("dmca.not_found", "DMCA claim not found."));

        claim.Status = request.Status;
        claim.HandledByUserId = moderatorId;
        claim.ResolutionNote = request.ResolutionNote.Trim();

        if (request.ApplyTakedown && claim.ModId.HasValue)
        {
            await modLookup.SetModQuarantineAsync(claim.ModId.Value, true, $"DMCA Takedown: {claim.ClaimantName}", cancellationToken);
        }

        AddAudit(moderatorId, "dmca.handled", "DmcaClaim", claim.Id.ToString(), $"Status={request.Status}, Takedown={request.ApplyTakedown}");
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(claim);
    }

    public async Task<Result<UserSanction>> IssueSanctionAsync(Guid moderatorId, IssueSanctionRequest request, CancellationToken cancellationToken = default)
    {
        var sanction = new UserSanction
        {
            TargetUserId = request.TargetUserId,
            IssuedByUserId = moderatorId,
            Type = request.Type,
            Reason = request.Reason.Trim(),
            ExpiresAtUtc = request.ExpiresAtUtc,
            IsActive = true
        };

        dbContext.Sanctions.Add(sanction);
        if (request.Type is SanctionType.TempBan or SanctionType.PermanentBan)
        {
            await userDirectory.SetBanStatusAsync(
                request.TargetUserId,
                true,
                request.Type == SanctionType.PermanentBan ? null : request.ExpiresAtUtc,
                cancellationToken);
        }

        AddAudit(moderatorId, $"sanction.{request.Type}", "User", request.TargetUserId.ToString(), request.Reason);
        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Moderation,
            $"sanction.{request.Type}",
            ActorUserId: moderatorId,
            TargetType: "User",
            TargetId: request.TargetUserId.ToString(),
            Summary: request.Reason), cancellationToken);
        return Result.Success(sanction);
    }

    public async Task<Result<PagedResponse<AuditLogEntry>>> ListAuditLogsAsync(PagedRequest paging, CancellationToken cancellationToken = default)
    {
        var query = dbContext.AuditLogs.AsNoTracking();
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).Skip(paging.Skip).Take(paging.NormalizedPageSize).ToListAsync(cancellationToken);
        return Result.Success(new PagedResponse<AuditLogEntry>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    private void AddAudit(Guid actorId, string action, string targetType, string targetId, string summary) =>
        dbContext.AuditLogs.Add(new AuditLogEntry
        {
            ActorUserId = actorId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Summary = summary
        });
}

public sealed class AdminLoginAuditEventHandler(ModerationDbContext dbContext) : IIntegrationEventHandler
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web);
    public string EventType => AdminLoginAuditIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = System.Text.Json.JsonSerializer.Deserialize<AdminLoginAuditIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is null)
        {
            return;
        }

        dbContext.AuditLogs.Add(new AuditLogEntry
        {
            ActorUserId = evt.ActorUserId,
            Action = evt.IsSuccess ? "auth.admin_login.success" : "auth.admin_login.unauthorized",
            TargetType = "AdminPortal",
            TargetId = evt.Identifier,
            Summary = $"IP={evt.ClientIp} | {evt.Reason}"
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

public static class ModerationModuleExtensions
{
    public static IServiceCollection AddModerationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<ModerationDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Moderation));
        services.AddScoped<IModerationService, ModerationService>();
        services.AddScoped<IIntegrationEventHandler, AdminLoginAuditEventHandler>();
        return services;
    }

    public static RouteGroupBuilder MapModerationEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        api.MapPost("/reports", async (CreateReportRequest request, ICurrentUser user, IModerationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.CreateReportAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/moderation/reports/{result.Value.Id}", result.Value) : mapResult(result);
        }).WithTags("Moderation").RequireAuthorization();

        api.MapPost("/dmca", async (CreateDmcaRequest request, IModerationService service, CancellationToken ct) =>
        {
            var result = await service.SubmitDmcaAsync(request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/moderation/dmca/{result.Value.Id}", result.Value) : mapResult(result);
        }).WithTags("Moderation").AllowAnonymous();

        var mod = api.MapGroup("/moderation").WithTags("Moderation").RequireAuthorization(PolicyNames.RequireModerator);

        mod.MapGet("/reports", async (ReportStatus? status, int? page, int? pageSize, IModerationService service, CancellationToken ct) =>
        {
            var result = await service.ListReportsAsync(status, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        mod.MapPost("/reports/{reportId:guid}/resolve", async (Guid reportId, ResolveReportRequest request, ICurrentUser user, IModerationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ResolveReportAsync(reportId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        mod.MapPost("/mods/{modId:guid}/quarantine", async (Guid modId, bool quarantine, string reason, ICurrentUser user, IModerationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.SetModQuarantineAsync(modId, user.UserId.Value, quarantine, reason, ct);
            return result.IsSuccess ? Results.Ok(new { modId, isQuarantined = quarantine }) : mapResult(result);
        });

        mod.MapGet("/dmca", async (IModerationService service, CancellationToken ct) =>
        {
            var result = await service.ListDmcaAsync(ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        mod.MapPost("/dmca/{claimId:guid}/handle", async (Guid claimId, HandleDmcaRequest request, ICurrentUser user, IModerationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.HandleDmcaAsync(claimId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        mod.MapPost("/sanctions", async (IssueSanctionRequest request, ICurrentUser user, IModerationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.IssueSanctionAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/moderation/sanctions/{result.Value.Id}", result.Value) : mapResult(result);
        });

        mod.MapGet("/audit-logs", async (int? page, int? pageSize, IModerationService service, CancellationToken ct) =>
        {
            var result = await service.ListAuditLogsAsync(new PagedRequest(page ?? 1, pageSize ?? 50), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        return api;
    }
}
