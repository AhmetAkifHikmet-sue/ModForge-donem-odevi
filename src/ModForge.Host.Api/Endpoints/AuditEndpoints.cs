using ModForge.Platform.Audit;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;

namespace ModForge.Host.Api.Endpoints;

public static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder api)
    {
        var audit = api.MapGroup("/audit").WithTags("Audit & Activity Logs");

        audit.MapGet("/logs", async (
            AuditCategory? category,
            Guid? actorUserId,
            string? q,
            bool? isSuccess,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtc,
            int? page,
            int? pageSize,
            IActivityAuditQueryService queryService,
            CancellationToken ct) =>
        {
            var query = new ActivityAuditQuery(category, actorUserId, q, isSuccess, fromUtc, toUtc);
            var result = await queryService.ListAsync(query, new PagedRequest(page ?? 1, pageSize ?? 50), ct);
            return Results.Ok(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        audit.MapGet("/summary", async (
            IActivityAuditQueryService queryService,
            CancellationToken ct) =>
        {
            var summary = await queryService.GetSummaryAsync(ct);
            return Results.Ok(summary);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        audit.MapGet("/my-activity", async (
            AuditCategory? category,
            string? q,
            int? page,
            int? pageSize,
            ICurrentUser currentUser,
            IActivityAuditQueryService queryService,
            CancellationToken ct) =>
        {
            if (currentUser.UserId is null)
            {
                return Results.Unauthorized();
            }

            var query = new ActivityAuditQuery(category, currentUser.UserId.Value, q);
            var result = await queryService.ListAsync(query, new PagedRequest(page ?? 1, pageSize ?? 30), ct);
            return Results.Ok(result);
        }).RequireAuthorization();

        audit.MapGet("/export/csv", async (
            AuditCategory? category,
            Guid? actorUserId,
            string? q,
            bool? isSuccess,
            IActivityAuditQueryService queryService,
            CancellationToken ct) =>
        {
            var bytes = await queryService.ExportCsvAsync(new ActivityAuditQuery(category, actorUserId, q, isSuccess), ct);
            return Results.File(bytes, "text/csv; charset=utf-8", "modforge-audit-logs.csv");
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        return api;
    }
}
