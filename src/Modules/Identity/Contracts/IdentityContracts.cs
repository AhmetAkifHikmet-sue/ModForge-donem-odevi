using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Identity.Contracts;

public sealed record UserSummaryDto(
    Guid Id,
    string UserName,
    string DisplayName,
    string? AvatarUrl,
    bool IsVerifiedAuthor,
    bool IsBanned,
    string PreferredLanguage,
    IReadOnlyList<string> Roles,
    bool IsActive = true);

public sealed record ApiKeyValidationResult(
    Guid UserId,
    string UserName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Scopes,
    Guid ApiKeyId);

public interface IUserDirectoryService
{
    Task<UserSummaryDto?> GetSummaryAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, UserSummaryDto>> GetSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserSummaryDto>> GetActiveSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);
    Task<bool> IsUserBannedAsync(Guid userId, CancellationToken cancellationToken = default);
    Task SetBanStatusAsync(Guid userId, bool isBanned, DateTimeOffset? bannedUntilUtc, CancellationToken cancellationToken = default);
    Task PromoteToModAuthorAsync(Guid userId, CancellationToken cancellationToken = default);
}

public interface IApiKeyValidator
{
    Task<ApiKeyValidationResult?> ValidateAsync(string rawApiKey, CancellationToken cancellationToken = default);
}

public sealed record UserRegisteredIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid UserId,
    string UserName,
    string Email,
    string PreferredLanguage) : IIntegrationEvent
{
    public const string TypeName = "identity.user.registered.v1";
    public string EventType => TypeName;
}

public sealed record AdminLoginAuditIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid ActorUserId,
    string Identifier,
    string ClientIp,
    bool IsSuccess,
    string Reason) : IIntegrationEvent
{
    public const string TypeName = "identity.admin_login.audited.v1";
    public string EventType => TypeName;

    public static AdminLoginAuditIntegrationEvent SuccessEvent(
        Guid userId,
        string identifier,
        string clientIp,
        DateTimeOffset occurredAtUtc) =>
        new(Guid.NewGuid(), occurredAtUtc, userId, identifier, clientIp, true, "Admin portal sign-in succeeded.");

    public static AdminLoginAuditIntegrationEvent UnauthorizedEvent(
        Guid? userId,
        string identifier,
        string clientIp,
        string reason,
        DateTimeOffset occurredAtUtc) =>
        new(Guid.NewGuid(), occurredAtUtc, userId ?? Guid.Empty, identifier, clientIp, false, reason);
}
