using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Pagination;

namespace ModForge.Platform.Audit;

public sealed class ActivityAuditLog : Entity
{
    public AuditCategory Category { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public string? ActorUserName { get; set; }
    public string? ActorEmail { get; set; }
    public string? ActorRole { get; set; }
    public string TargetType { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string? TargetTitle { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public long? AmountCents { get; set; }
    public string? Currency { get; set; }
    public bool IsSuccess { get; set; } = true;
    public string? ClientIp { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record ActivityAuditLogDto(
    Guid Id,
    AuditCategory Category,
    string CategoryName,
    string Action,
    Guid? ActorUserId,
    string? ActorUserName,
    string? ActorEmail,
    string? ActorRole,
    string TargetType,
    string TargetId,
    string? TargetTitle,
    string Summary,
    string? OldValuesJson,
    string? NewValuesJson,
    long? AmountCents,
    string? Currency,
    bool IsSuccess,
    string? ClientIp,
    string? UserAgent,
    DateTimeOffset OccurredAtUtc);

public sealed record ActivityAuditSummaryDto(
    long TotalEvents,
    long AuthSuccessCount,
    long AuthFailedCount,
    long PurchaseCount,
    long TotalPurchaseVolumeCents,
    long ChangeCount,
    long DownloadCount,
    long ModerationCount,
    long Last24HoursCount);

public sealed record ActivityAuditQuery(
    AuditCategory? Category = null,
    Guid? ActorUserId = null,
    string? Search = null,
    bool? IsSuccess = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null);

public interface IActivityAuditQueryService
{
    Task<PagedResponse<ActivityAuditLogDto>> ListAsync(
        ActivityAuditQuery query,
        PagedRequest paging,
        CancellationToken cancellationToken = default);

    Task<ActivityAuditSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);

    Task<byte[]> ExportCsvAsync(ActivityAuditQuery query, CancellationToken cancellationToken = default);
}

public sealed class PlatformActivityAuditService(
    PlatformDbContext dbContext,
    ICurrentUser currentUser,
    IHttpContextAccessor httpContextAccessor,
    IClock clock,
    ILogger<PlatformActivityAuditService> logger) : IActivityAuditService, IActivityAuditQueryService
{
    public async Task RecordAsync(AuditActivityRecord entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var httpContext = httpContextAccessor.HttpContext;
        var resolvedIp = !string.IsNullOrWhiteSpace(entry.ClientIp)
            ? entry.ClientIp
            : httpContext?.Connection.RemoteIpAddress?.ToString();
        var resolvedUserAgent = !string.IsNullOrWhiteSpace(entry.UserAgent)
            ? entry.UserAgent
            : httpContext?.Request.Headers.UserAgent.ToString();

        var resolvedActorId = entry.ActorUserId ?? currentUser.UserId;
        var resolvedUserName = !string.IsNullOrWhiteSpace(entry.ActorUserName)
            ? entry.ActorUserName
            : currentUser.UserName;
        var resolvedEmail = !string.IsNullOrWhiteSpace(entry.ActorEmail)
            ? entry.ActorEmail
            : currentUser.Email;
        var resolvedRole = !string.IsNullOrWhiteSpace(entry.ActorRole)
            ? entry.ActorRole
            : currentUser.Roles.FirstOrDefault();

        var now = clock.UtcNow;
        var entity = new ActivityAuditLog
        {
            Category = entry.Category,
            Action = Truncate(entry.Action, 120) ?? "unknown",
            ActorUserId = resolvedActorId,
            ActorUserName = Truncate(resolvedUserName, 120),
            ActorEmail = Truncate(resolvedEmail, 240),
            ActorRole = Truncate(resolvedRole, 64),
            TargetType = Truncate(entry.TargetType, 80) ?? string.Empty,
            TargetId = Truncate(entry.TargetId, 160) ?? string.Empty,
            TargetTitle = Truncate(entry.TargetTitle, 240),
            Summary = Truncate(entry.Summary, 1000) ?? string.Empty,
            OldValuesJson = Truncate(entry.OldValuesJson, 4000),
            NewValuesJson = Truncate(entry.NewValuesJson, 4000),
            AmountCents = entry.AmountCents,
            Currency = Truncate(entry.Currency, 12),
            IsSuccess = entry.IsSuccess,
            ClientIp = Truncate(resolvedIp, 64),
            UserAgent = Truncate(resolvedUserAgent, 300),
            OccurredAtUtc = now
        };
        entity.Touch(now);

        try
        {
            dbContext.ActivityAuditLogs.Add(entity);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not persist activity audit log for {Action}.", entity.Action);
        }
    }

    public async Task<PagedResponse<ActivityAuditLogDto>> ListAsync(
        ActivityAuditQuery query,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var baseQuery = BuildFilteredQuery(query);
        var total = await baseQuery.LongCountAsync(cancellationToken);
        var items = await baseQuery
            .OrderByDescending(x => x.OccurredAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(x => new ActivityAuditLogDto(
                x.Id,
                x.Category,
                x.Category.ToString(),
                x.Action,
                x.ActorUserId,
                x.ActorUserName,
                x.ActorEmail,
                x.ActorRole,
                x.TargetType,
                x.TargetId,
                x.TargetTitle,
                x.Summary,
                x.OldValuesJson,
                x.NewValuesJson,
                x.AmountCents,
                x.Currency,
                x.IsSuccess,
                x.ClientIp,
                x.UserAgent,
                x.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResponse<ActivityAuditLogDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, total);
    }

    public async Task<ActivityAuditSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var logs = dbContext.ActivityAuditLogs.AsNoTracking();
        var since24h = clock.UtcNow.AddHours(-24);

        var total = await logs.LongCountAsync(cancellationToken);
        var authSuccess = await logs.LongCountAsync(x => x.Category == AuditCategory.Auth && x.IsSuccess, cancellationToken);
        var authFailed = await logs.LongCountAsync(x => x.Category == AuditCategory.Auth && !x.IsSuccess, cancellationToken);
        var purchases = await logs.LongCountAsync(x => x.Category == AuditCategory.Purchase, cancellationToken);
        var volume = await logs
            .Where(x => x.Category == AuditCategory.Purchase && x.Action == "order.completed" && x.AmountCents != null)
            .SumAsync(x => x.AmountCents ?? 0, cancellationToken);
        var changes = await logs.LongCountAsync(x => x.Category == AuditCategory.Change, cancellationToken);
        var downloads = await logs.LongCountAsync(x => x.Category == AuditCategory.Download, cancellationToken);
        var moderation = await logs.LongCountAsync(x => x.Category == AuditCategory.Moderation, cancellationToken);
        var last24h = await logs.LongCountAsync(x => x.OccurredAtUtc >= since24h, cancellationToken);

        return new ActivityAuditSummaryDto(
            total, authSuccess, authFailed, purchases, volume, changes, downloads, moderation, last24h);
    }

    public async Task<byte[]> ExportCsvAsync(ActivityAuditQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await BuildFilteredQuery(query)
            .OrderByDescending(x => x.OccurredAtUtc)
            .Take(2000)
            .ToListAsync(cancellationToken);

        var sb = new StringBuilder();
        sb.AppendLine("OccurredAtUtc,Category,Action,IsSuccess,ActorUserId,ActorUserName,ActorEmail,ActorRole,TargetType,TargetId,TargetTitle,AmountCents,Currency,ClientIp,Summary");

        foreach (var r in rows)
        {
            sb.Append(CsvEscape(r.OccurredAtUtc.ToString("O", CultureInfo.InvariantCulture))).Append(',')
              .Append(CsvEscape(r.Category.ToString())).Append(',')
              .Append(CsvEscape(r.Action)).Append(',')
              .Append(r.IsSuccess ? "true" : "false").Append(',')
              .Append(CsvEscape(r.ActorUserId?.ToString() ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.ActorUserName ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.ActorEmail ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.ActorRole ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.TargetType)).Append(',')
              .Append(CsvEscape(r.TargetId)).Append(',')
              .Append(CsvEscape(r.TargetTitle ?? string.Empty)).Append(',')
              .Append(r.AmountCents?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',')
              .Append(CsvEscape(r.Currency ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.ClientIp ?? string.Empty)).Append(',')
              .Append(CsvEscape(r.Summary))
              .AppendLine();
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private IQueryable<ActivityAuditLog> BuildFilteredQuery(ActivityAuditQuery query)
    {
        var baseQuery = dbContext.ActivityAuditLogs.AsNoTracking();

        if (query.Category.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Category == query.Category.Value);
        }

        if (query.ActorUserId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.ActorUserId == query.ActorUserId.Value);
        }

        if (query.IsSuccess.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.IsSuccess == query.IsSuccess.Value);
        }

        if (query.FromUtc.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.OccurredAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.OccurredAtUtc <= query.ToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(x =>
                x.Action.ToLower().Contains(term)
                || x.Summary.ToLower().Contains(term)
                || x.TargetType.ToLower().Contains(term)
                || x.TargetId.ToLower().Contains(term)
                || (x.TargetTitle != null && x.TargetTitle.ToLower().Contains(term))
                || (x.ActorUserName != null && x.ActorUserName.ToLower().Contains(term))
                || (x.ActorEmail != null && x.ActorEmail.ToLower().Contains(term)));
        }

        return baseQuery;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }
}
