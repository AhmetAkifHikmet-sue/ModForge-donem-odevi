namespace ModForge.SharedKernel.Abstractions;

public enum AuditCategory
{
    Auth = 1,
    Purchase = 2,
    Change = 3,
    Download = 4,
    Moderation = 5
}

public sealed record AuditActivityRecord(
    AuditCategory Category,
    string Action,
    Guid? ActorUserId = null,
    string? ActorUserName = null,
    string? ActorEmail = null,
    string? ActorRole = null,
    string TargetType = "",
    string TargetId = "",
    string? TargetTitle = null,
    string Summary = "",
    string? OldValuesJson = null,
    string? NewValuesJson = null,
    long? AmountCents = null,
    string? Currency = null,
    bool IsSuccess = true,
    string? ClientIp = null,
    string? UserAgent = null);

public interface IActivityAuditService
{
    Task RecordAsync(AuditActivityRecord entry, CancellationToken cancellationToken = default);
}

public sealed class NoOpActivityAuditService : IActivityAuditService
{
    public static readonly NoOpActivityAuditService Instance = new();

    private NoOpActivityAuditService()
    {
    }

    public Task RecordAsync(AuditActivityRecord entry, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
