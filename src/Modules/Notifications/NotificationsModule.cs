using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Email;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Notifications;

public enum FollowTargetType { Mod = 1, Author = 2, ForumTopic = 3, Collection = 4 }

public sealed class NotificationItem : Entity
{
    public Guid UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? LinkUrl { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAtUtc { get; set; }
}

public sealed class UserFollow : Entity
{
    public Guid UserId { get; set; }
    public FollowTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
}

public sealed class NotificationPreference : Entity
{
    public Guid UserId { get; set; }
    public bool EmailOnModUpdate { get; set; } = true;
    public bool EmailOnCommentReply { get; set; } = true;
    public bool EmailOnDirectMessage { get; set; } = true;
    public bool InAppEnabled { get; set; } = true;
}

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<NotificationItem> Notifications => Set<NotificationItem>();
    public DbSet<UserFollow> Follows => Set<UserFollow>();
    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Notifications);

        modelBuilder.Entity<NotificationItem>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(80).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAtUtc });
        });

        modelBuilder.Entity<UserFollow>(e =>
        {
            e.ToTable("user_follows");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.TargetType, x.TargetId }).IsUnique();
            e.HasIndex(x => new { x.TargetType, x.TargetId });
        });

        modelBuilder.Entity<NotificationPreference>(e =>
        {
            e.ToTable("notification_preferences");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId).IsUnique();
        });
    }
}

public interface IPresenceTracker
{
    bool AddConnection(Guid userId, string connectionId);
    bool RemoveConnection(Guid userId, string connectionId);
    bool IsOnline(Guid userId);
    IReadOnlyCollection<Guid> GetOnlineUserIds();
}

public sealed class InMemoryPresenceTracker : IPresenceTracker
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _connections = new();

    public bool AddConnection(Guid userId, string connectionId)
    {
        var userConnections = _connections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));
        var wasEmpty = userConnections.IsEmpty;
        userConnections.TryAdd(connectionId, 0);
        return wasEmpty && userConnections.Count == 1;
    }

    public bool RemoveConnection(Guid userId, string connectionId)
    {
        if (!_connections.TryGetValue(userId, out var userConnections))
        {
            return false;
        }

        userConnections.TryRemove(connectionId, out _);
        if (!userConnections.IsEmpty)
        {
            return false;
        }

        return _connections.TryRemove(new KeyValuePair<Guid, ConcurrentDictionary<string, byte>>(userId, userConnections));
    }

    public bool IsOnline(Guid userId) =>
        _connections.TryGetValue(userId, out var userConnections) && !userConnections.IsEmpty;

    public IReadOnlyCollection<Guid> GetOnlineUserIds() =>
        _connections.Where(kv => !kv.Value.IsEmpty).Select(kv => kv.Key).ToArray();
}

[Authorize]
public sealed class NotificationsHub(IPresenceTracker presenceTracker) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.UserIdentifier;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
            if (Guid.TryParse(userId, out var parsedId) && presenceTracker.AddConnection(parsedId, Context.ConnectionId))
            {
                await Clients.All.SendAsync("OnlineStatusChanged", new { userId = parsedId, isOnline = true });
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.UserIdentifier;
        if (!string.IsNullOrWhiteSpace(userId)
            && Guid.TryParse(userId, out var parsedId)
            && presenceTracker.RemoveConnection(parsedId, Context.ConnectionId))
        {
            await Clients.All.SendAsync("OnlineStatusChanged", new { userId = parsedId, isOnline = false });
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task SendTyping(Guid recipientUserId, Guid conversationId, bool isTyping)
    {
        if (!Guid.TryParse(Context.UserIdentifier, out var senderId) || recipientUserId == Guid.Empty)
        {
            return;
        }

        await Clients.Group($"user:{recipientUserId}")
            .SendAsync("ReceiveTyping", new { senderId, conversationId, isTyping });
    }
}

public interface IRealtimeMessagingNotifier
{
    Task NotifyMessagesReadAsync(
        Guid recipientUserId,
        Guid conversationId,
        Guid readerUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken = default);

    Task NotifyDirectMessageAsync(
        Guid recipientUserId,
        object messagePayload,
        CancellationToken cancellationToken = default);
}

public sealed class RealtimeMessagingNotifier(IHubContext<NotificationsHub> hubContext) : IRealtimeMessagingNotifier
{
    public Task NotifyMessagesReadAsync(
        Guid recipientUserId,
        Guid conversationId,
        Guid readerUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken = default) =>
        hubContext.Clients.Group($"user:{recipientUserId}")
            .SendAsync("MessagesRead", new { conversationId, readerUserId, readAtUtc }, cancellationToken);

    public Task NotifyDirectMessageAsync(
        Guid recipientUserId,
        object messagePayload,
        CancellationToken cancellationToken = default) =>
        hubContext.Clients.Group($"user:{recipientUserId}")
            .SendAsync("ReceiveDirectMessage", messagePayload, cancellationToken);
}

public sealed record SendNotificationDto(Guid UserId, string Type, string Title, string Message, string? LinkUrl = null, bool SendEmail = true);
public sealed record ToggleFollowRequest(FollowTargetType TargetType, Guid TargetId);
public sealed record FollowedModDetailDto(
    Guid ModId,
    string GameSlug,
    string GameName,
    string ModSlug,
    string Title,
    string? ThumbnailUrl,
    bool IsPaid,
    long PriceCents,
    double AverageRating,
    int ReviewCount,
    long EndorsementCount,
    DateTimeOffset UpdatedAtUtc);
public sealed record FollowedAuthorDetailDto(
    Guid UserId,
    string UserName,
    string DisplayName,
    string? AvatarUrl,
    bool IsVerifiedAuthor);
public sealed record FollowDetailsResponse(
    IReadOnlyList<FollowedModDetailDto> Mods,
    IReadOnlyList<FollowedAuthorDetailDto> Authors);
public sealed record FollowStatusResponse(int FollowerCount, bool IsFollowing);
public sealed record UpdatePreferencesRequest(bool EmailOnModUpdate, bool EmailOnCommentReply, bool EmailOnDirectMessage, bool InAppEnabled);
public sealed record CreatorPlayerResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    string? AvatarUrl,
    bool IsFollower,
    int OwnedModCount,
    bool IsOnline);
public sealed record CreatorNotifyPlayersRequest(
    string Title,
    string Message,
    bool SendToAll,
    IReadOnlyList<Guid>? TargetUserIds,
    string? LinkUrl = null);

public interface ICreatorPlayersService
{
    Task<Result<PagedResponse<CreatorPlayerResponse>>> ListPlayersAsync(
        Guid authorUserId,
        string? search,
        PagedRequest paging,
        CancellationToken cancellationToken = default);

    Task<Result<int>> NotifyPlayersAsync(
        Guid authorUserId,
        CreatorNotifyPlayersRequest request,
        CancellationToken cancellationToken = default);
}

public interface INotificationPublisher
{
    Task PublishAsync(SendNotificationDto dto, CancellationToken cancellationToken = default);
    Task NotifyFollowersAsync(FollowTargetType targetType, Guid targetId, string type, string title, string message, string? linkUrl, CancellationToken cancellationToken = default);
}

public interface INotificationService
{
    Task<Result<PagedResponse<NotificationItem>>> ListForUserAsync(Guid userId, bool unreadOnly, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result> MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken = default);
    Task<Result> MarkAllAsReadAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<bool>> ToggleFollowAsync(Guid userId, ToggleFollowRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<UserFollow>>> ListFollowsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<FollowDetailsResponse>> GetFollowDetailsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<FollowStatusResponse>> GetModFollowStatusAsync(Guid modId, Guid? userId, CancellationToken cancellationToken = default);
    Task<Result<NotificationPreference>> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<NotificationPreference>> UpdatePreferencesAsync(Guid userId, UpdatePreferencesRequest request, CancellationToken cancellationToken = default);
}

public sealed class NotificationPublisher(
    NotificationsDbContext dbContext,
    IHubContext<NotificationsHub> hubContext,
    IEmailSender emailSender,
    IUserDirectoryService userDirectory) : INotificationPublisher
{
    public async Task PublishAsync(SendNotificationDto dto, CancellationToken cancellationToken = default)
    {
        var item = new NotificationItem
        {
            UserId = dto.UserId,
            Type = dto.Type,
            Title = dto.Title,
            Message = dto.Message,
            LinkUrl = dto.LinkUrl
        };

        dbContext.Notifications.Add(item);
        await dbContext.SaveChangesAsync(cancellationToken);

        await hubContext.Clients.Group($"user:{dto.UserId}")
            .SendAsync("notificationReceived", new { item.Id, item.Type, item.Title, item.Message, item.LinkUrl, item.CreatedAtUtc }, cancellationToken);

        if (dto.SendEmail)
        {
            var user = await userDirectory.GetSummaryAsync(dto.UserId, cancellationToken);
            if (user is not null)
            {
                var prefs = await dbContext.Preferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == dto.UserId, cancellationToken);
                if (prefs is null || prefs.EmailOnModUpdate)
                {
                    await emailSender.SendAsync($"{user.UserName}@users.modforge.local", dto.Title, dto.Message, user.PreferredLanguage, cancellationToken);
                }
            }
        }
    }

    public async Task NotifyFollowersAsync(
        FollowTargetType targetType,
        Guid targetId,
        string type,
        string title,
        string message,
        string? linkUrl,
        CancellationToken cancellationToken = default)
    {
        var followerIds = await dbContext.Follows.AsNoTracking()
            .Where(f => f.TargetType == targetType && f.TargetId == targetId)
            .Select(f => f.UserId)
            .ToListAsync(cancellationToken);

        foreach (var followerId in followerIds)
        {
            await PublishAsync(new SendNotificationDto(followerId, type, title, message, linkUrl), cancellationToken);
        }
    }
}

public sealed class NotificationService(
    NotificationsDbContext dbContext,
    IModLookupService modLookup,
    IUserDirectoryService userDirectory,
    IClock clock) : INotificationService
{
    public async Task<Result<PagedResponse<NotificationItem>>> ListForUserAsync(Guid userId, bool unreadOnly, PagedRequest paging, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(n => n.CreatedAtUtc).Skip(paging.Skip).Take(paging.NormalizedPageSize).ToListAsync(cancellationToken);
        return Result.Success(new PagedResponse<NotificationItem>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result> MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken = default)
    {
        var item = await dbContext.Notifications.FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);
        if (item is null) return Result.Failure(Error.NotFound("notification.not_found", "Notification not found."));
        item.IsRead = true;
        item.ReadAtUtc = clock.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> MarkAllAsReadAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var items = await dbContext.Notifications.Where(n => n.UserId == userId && !n.IsRead).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            item.IsRead = true;
            item.ReadAtUtc = clock.UtcNow;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<bool>> ToggleFollowAsync(Guid userId, ToggleFollowRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.TargetType) || request.TargetId == Guid.Empty)
        {
            return Result.Failure<bool>(Error.Validation("validation.failed", "Valid target type and target id are required."));
        }

        var existing = await dbContext.Follows.FirstOrDefaultAsync(
            f => f.UserId == userId && f.TargetType == request.TargetType && f.TargetId == request.TargetId,
            cancellationToken);
        if (existing is not null)
        {
            dbContext.Follows.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success(false);
        }

        dbContext.Follows.Add(new UserFollow { UserId = userId, TargetType = request.TargetType, TargetId = request.TargetId });
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(true);
    }

    public async Task<Result<IReadOnlyList<UserFollow>>> ListFollowsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var items = await dbContext.Follows.AsNoTracking().Where(f => f.UserId == userId).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<UserFollow>>(items);
    }

    public async Task<Result<FollowDetailsResponse>> GetFollowDetailsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var follows = await dbContext.Follows.AsNoTracking()
            .Where(f => f.UserId == userId
                && (f.TargetType == FollowTargetType.Mod || f.TargetType == FollowTargetType.Author))
            .OrderByDescending(f => f.CreatedAtUtc)
            .Select(f => new { f.TargetType, f.TargetId })
            .ToListAsync(cancellationToken);

        var modIds = follows
            .Where(f => f.TargetType == FollowTargetType.Mod)
            .Select(f => f.TargetId)
            .Distinct()
            .ToArray();

        var authorIds = follows
            .Where(f => f.TargetType == FollowTargetType.Author)
            .Select(f => f.TargetId)
            .Distinct()
            .ToArray();

        List<FollowedModDetailDto> mods = [];
        if (modIds.Length > 0)
        {
            var modMap = await modLookup.GetByIdsAsync(modIds, cancellationToken);
            foreach (var id in modIds)
            {
                if (modMap.TryGetValue(id, out var mod) && !mod.IsDeleted)
                {
                    mods.Add(new FollowedModDetailDto(
                        mod.Id,
                        mod.GameSlug,
                        mod.GameName,
                        mod.Slug,
                        mod.Title,
                        mod.ThumbnailUrl,
                        mod.IsPaid,
                        mod.PriceCents,
                        mod.AverageRating,
                        mod.ReviewCount,
                        mod.EndorsementCount,
                        mod.UpdatedAtUtc));
                }
            }
        }

        List<FollowedAuthorDetailDto> authors = [];
        if (authorIds.Length > 0)
        {
            var authorMap = await userDirectory.GetSummariesAsync(authorIds, cancellationToken);
            foreach (var id in authorIds)
            {
                if (authorMap.TryGetValue(id, out var author) && author.IsActive)
                {
                    authors.Add(new FollowedAuthorDetailDto(
                        author.Id,
                        author.UserName,
                        author.DisplayName,
                        author.AvatarUrl,
                        author.IsVerifiedAuthor));
                }
            }
        }

        return Result.Success(new FollowDetailsResponse(mods, authors));
    }

    public async Task<Result<FollowStatusResponse>> GetModFollowStatusAsync(
        Guid modId,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Follows.AsNoTracking()
            .Where(f => f.TargetType == FollowTargetType.Mod && f.TargetId == modId);

        var followerCount = await query.CountAsync(cancellationToken);
        var isFollowing = userId.HasValue
            && await query.AnyAsync(f => f.UserId == userId.Value, cancellationToken);

        return Result.Success(new FollowStatusResponse(followerCount, isFollowing));
    }

    public async Task<Result<NotificationPreference>> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var prefs = await dbContext.Preferences.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? new NotificationPreference { UserId = userId };
        return Result.Success(prefs);
    }

    public async Task<Result<NotificationPreference>> UpdatePreferencesAsync(Guid userId, UpdatePreferencesRequest request, CancellationToken cancellationToken = default)
    {
        var prefs = await dbContext.Preferences.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (prefs is null)
        {
            prefs = new NotificationPreference { UserId = userId };
            dbContext.Preferences.Add(prefs);
        }

        prefs.EmailOnModUpdate = request.EmailOnModUpdate;
        prefs.EmailOnCommentReply = request.EmailOnCommentReply;
        prefs.EmailOnDirectMessage = request.EmailOnDirectMessage;
        prefs.InAppEnabled = request.InAppEnabled;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(prefs);
    }
}

public sealed class UserRegisteredNotificationHandler(IEmailSender emailSender) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => UserRegisteredIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<UserRegisteredIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is null) return;

        var subject = evt.PreferredLanguage == SupportedLanguages.Turkish
            ? "ModForge'a Hoş Geldiniz!"
            : "Welcome to ModForge!";
        var body = evt.PreferredLanguage == SupportedLanguages.Turkish
            ? $"Merhaba {evt.UserName}, hesabınız başarıyla oluşturuldu."
            : $"Hello {evt.UserName}, your account has been created successfully.";

        await emailSender.SendAsync(evt.Email, subject, body, evt.PreferredLanguage, cancellationToken);
    }
}

public sealed class ModPublishedNotificationHandler(INotificationPublisher publisher) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => ModPublishedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<ModPublishedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is null) return;

        await publisher.NotifyFollowersAsync(
            FollowTargetType.Author,
            evt.AuthorId,
            "mod.published",
            $"Yeni mod: {evt.Title}",
            $"{evt.Title} artık {evt.GameSlug} için yayında.",
            $"/games/{evt.GameSlug}/mods/{evt.ModSlug}",
            cancellationToken);
    }
}

public sealed class CreatorPlayersService(
    NotificationsDbContext dbContext,
    IModLookupService modLookup,
    IModOwnershipLookup modOwnershipLookup,
    IUserDirectoryService userDirectory,
    IPresenceTracker presenceTracker,
    INotificationPublisher publisher) : ICreatorPlayersService
{
    public async Task<Result<PagedResponse<CreatorPlayerResponse>>> ListPlayersAsync(
        Guid authorUserId,
        string? search,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var modIds = await modLookup.GetAuthorModIdsAsync(authorUserId, cancellationToken);
        var followerIds = await dbContext.Follows
            .AsNoTracking()
            .Where(f =>
                (f.TargetType == FollowTargetType.Author && f.TargetId == authorUserId)
                || (modIds.Count > 0 && f.TargetType == FollowTargetType.Mod && modIds.Contains(f.TargetId)))
            .Select(f => f.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var ownedCounts = await modOwnershipLookup.GetOwnedModCountsForModsAsync(modIds, cancellationToken);
        var followerSet = followerIds.ToHashSet();
        var candidateIds = followerSet.Union(ownedCounts.Keys).ToArray();

        if (candidateIds.Length == 0)
        {
            return Result.Success(new PagedResponse<CreatorPlayerResponse>([], paging.NormalizedPage, paging.NormalizedPageSize, 0));
        }

        var activeUsers = await userDirectory.GetActiveSummariesAsync(candidateIds, cancellationToken);
        var filtered = activeUsers.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            filtered = filtered.Where(u =>
                u.DisplayName.ToLowerInvariant().Contains(term)
                || u.UserName.ToLowerInvariant().Contains(term));
        }

        var materialized = filtered.ToList();
        var total = materialized.LongCount();
        var pageItems = materialized
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(u => new CreatorPlayerResponse(
                u.Id,
                u.UserName,
                u.DisplayName,
                u.AvatarUrl,
                followerSet.Contains(u.Id),
                ownedCounts.TryGetValue(u.Id, out var count) ? count : 0,
                presenceTracker.IsOnline(u.Id)))
            .ToList();

        return Result.Success(new PagedResponse<CreatorPlayerResponse>(pageItems, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<int>> NotifyPlayersAsync(
        Guid authorUserId,
        CreatorNotifyPlayersRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Message))
        {
            return Result.Failure<int>(Error.Validation("validation.failed", "Title and message are required."));
        }

        var modIds = await modLookup.GetAuthorModIdsAsync(authorUserId, cancellationToken);
        var followerIds = await dbContext.Follows
            .AsNoTracking()
            .Where(f =>
                (f.TargetType == FollowTargetType.Author && f.TargetId == authorUserId)
                || (modIds.Count > 0 && f.TargetType == FollowTargetType.Mod && modIds.Contains(f.TargetId)))
            .Select(f => f.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var ownedCounts = await modOwnershipLookup.GetOwnedModCountsForModsAsync(modIds, cancellationToken);
        var audienceSet = followerIds.Union(ownedCounts.Keys).ToHashSet();

        IReadOnlyCollection<Guid> targets = request.SendToAll
            ? audienceSet
            : (request.TargetUserIds ?? []).Where(audienceSet.Contains).Distinct().ToArray();

        if (targets.Count == 0)
        {
            return Result.Success(0);
        }

        var activeRecipients = await userDirectory.GetActiveSummariesAsync(targets, cancellationToken);
        foreach (var recipient in activeRecipients)
        {
            await publisher.PublishAsync(
                new SendNotificationDto(
                    recipient.Id,
                    "creator.broadcast",
                    request.Title.Trim(),
                    request.Message.Trim(),
                    request.LinkUrl),
                cancellationToken);
        }

        return Result.Success(activeRecipients.Count);
    }
}

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<NotificationsDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Notifications));

        services.AddSingleton<IPresenceTracker, InMemoryPresenceTracker>();
        services.AddScoped<IRealtimeMessagingNotifier, RealtimeMessagingNotifier>();
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ICreatorPlayersService, CreatorPlayersService>();
        services.AddScoped<IIntegrationEventHandler, UserRegisteredNotificationHandler>();
        services.AddScoped<IIntegrationEventHandler, ModPublishedNotificationHandler>();
        return services;
    }

    public static RouteGroupBuilder MapNotificationsEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var notifications = api.MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();

        notifications.MapGet("/", async (bool? unreadOnly, int? page, int? pageSize, ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListForUserAsync(user.UserId.Value, unreadOnly ?? false, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        notifications.MapPost("/{id:guid}/read", async (Guid id, ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.MarkAsReadAsync(user.UserId.Value, id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        notifications.MapPost("/read-all", async (ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.MarkAllAsReadAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        notifications.MapGet("/preferences", async (ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetPreferencesAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        notifications.MapPut("/preferences", async (UpdatePreferencesRequest request, ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.UpdatePreferencesAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        var follows = api.MapGroup("/follows").WithTags("Notifications").RequireAuthorization();

        follows.MapGet("/", async (ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListFollowsAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        follows.MapGet("/details", async (ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetFollowDetailsAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        follows.MapPost("/toggle", async (ToggleFollowRequest request, ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ToggleFollowAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(new { isFollowing = result.Value }) : mapResult(result);
        });

        api.MapGet("/follows/mods/{modId:guid}/status", async (Guid modId, ICurrentUser user, INotificationService service, CancellationToken ct) =>
        {
            var result = await service.GetModFollowStatusAsync(modId, user.UserId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Notifications").AllowAnonymous();

        var creatorPlayers = api.MapGroup("/creator/players").WithTags("Creator Players").RequireAuthorization();

        creatorPlayers.MapGet("/", async (string? search, int? page, int? pageSize, ICurrentUser user, ICreatorPlayersService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListPlayersAsync(user.UserId.Value, search, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        creatorPlayers.MapPost("/notify", async (CreatorNotifyPlayersRequest request, ICurrentUser user, ICreatorPlayersService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.NotifyPlayersAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(new { sentCount = result.Value }) : mapResult(result);
        });

        return api;
    }
}
