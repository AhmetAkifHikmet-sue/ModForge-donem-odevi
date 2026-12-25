using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Notifications;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.Platform.Security;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;

namespace ModForge.Modules.Forum;

public sealed class ForumCategory : Entity
{
    public string Slug { get; set; } = string.Empty;
    public string NameTr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int TopicCount { get; set; }
}

public sealed class ForumTopic : Entity
{
    public Guid CategoryId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Guid AuthorUserId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public bool IsLocked { get; set; }
    public long ViewCount { get; set; }
    public int ReplyCount { get; set; }
    public ICollection<ForumPost> Posts { get; set; } = [];
}

public sealed class ForumPost : Entity
{
    public Guid TopicId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string AuthorNameSnapshot { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsSolution { get; set; }
}

public sealed class UserBadge : Entity
{
    public Guid UserId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string LabelTr { get; set; } = string.Empty;
    public string LabelEn { get; set; } = string.Empty;
}

public sealed class DirectConversation : Entity
{
    public Guid UserAId { get; set; }
    public Guid UserBId { get; set; }
    public DateTimeOffset LastMessageAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<DirectMessage> Messages { get; set; } = [];
}

public sealed class DirectMessage : Entity
{
    public Guid ConversationId { get; set; }
    public Guid SenderUserId { get; set; }
    public string SenderNameSnapshot { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAtUtc { get; set; }
    public Guid? AttachmentId { get; set; }
}

public sealed class DirectMessageAttachment : Entity
{
    public Guid UploaderUserId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string Sha256Hex { get; set; } = string.Empty;
}

public sealed class UserBlock : Entity
{
    public Guid BlockerUserId { get; set; }
    public Guid BlockedUserId { get; set; }
}

public sealed class ForumDbContext(DbContextOptions<ForumDbContext> options) : DbContext(options)
{
    public DbSet<ForumCategory> Categories => Set<ForumCategory>();
    public DbSet<ForumTopic> Topics => Set<ForumTopic>();
    public DbSet<ForumPost> Posts => Set<ForumPost>();
    public DbSet<UserBadge> Badges => Set<UserBadge>();
    public DbSet<DirectConversation> Conversations => Set<DirectConversation>();
    public DbSet<DirectMessage> Messages => Set<DirectMessage>();
    public DbSet<DirectMessageAttachment> Attachments => Set<DirectMessageAttachment>();
    public DbSet<UserBlock> Blocks => Set<UserBlock>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Forum);

        modelBuilder.Entity<ForumCategory>(e =>
        {
            e.ToTable("forum_categories");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<ForumTopic>(e =>
        {
            e.ToTable("forum_topics");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => new { x.CategoryId, x.IsPinned, x.CreatedAtUtc });
            e.HasMany(x => x.Posts).WithOne().HasForeignKey(p => p.TopicId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ForumPost>().ToTable("forum_posts").HasKey(x => x.Id);
        modelBuilder.Entity<UserBadge>(e =>
        {
            e.ToTable("user_badges");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<DirectConversation>(e =>
        {
            e.ToTable("direct_conversations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserAId, x.UserBId }).IsUnique();
            e.HasMany(x => x.Messages).WithOne().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DirectMessage>(e =>
        {
            e.ToTable("direct_messages");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ConversationId, x.CreatedAtUtc });
            e.HasIndex(x => x.AttachmentId);
        });

        modelBuilder.Entity<DirectMessageAttachment>(e =>
        {
            e.ToTable("dm_attachments");
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            e.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
            e.Property(x => x.Sha256Hex).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.UploaderUserId);
        });
        modelBuilder.Entity<UserBlock>(e =>
        {
            e.ToTable("user_blocks");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.BlockerUserId, x.BlockedUserId }).IsUnique();
        });
    }
}

public sealed record CreateForumTopicRequest(Guid CategoryId, string Title, string Body);
public sealed record CreateForumPostRequest(string Body);
public sealed record SendDirectMessageRequest(Guid RecipientUserId, string Body, Guid? AttachmentId = null);
public sealed record DirectMessageAttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, string DownloadUrl);
public sealed record DirectMessageDto(
    Guid Id,
    Guid ConversationId,
    Guid SenderUserId,
    string SenderNameSnapshot,
    string Body,
    bool IsRead,
    DateTimeOffset? ReadAtUtc,
    DirectMessageAttachmentDto? Attachment,
    DateTimeOffset CreatedAtUtc);

public sealed record OpenedAttachmentDto(Stream Stream, string FileName, string ContentType);

public interface IForumService
{
    Task<Result<IReadOnlyList<ForumCategory>>> ListCategoriesAsync(CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<ForumTopic>>> ListTopicsAsync(Guid? categoryId, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<ForumTopic>> GetTopicAsync(Guid topicId, CancellationToken cancellationToken = default);
    Task<Result<ForumTopic>> CreateTopicAsync(Guid authorId, CreateForumTopicRequest request, CancellationToken cancellationToken = default);
    Task<Result<ForumPost>> ReplyToTopicAsync(Guid topicId, Guid authorId, CreateForumPostRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<UserBadge>>> GetUserBadgesAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DirectConversation>>> ListConversationsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DirectMessageDto>>> GetConversationMessagesAsync(Guid userId, Guid conversationId, string? query, CancellationToken cancellationToken = default);
    Task<Result<int>> MarkConversationReadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken = default);
    Task<Result<DirectMessageAttachmentDto>> UploadMessageAttachmentAsync(Guid userId, string fileName, string contentType, Stream content, long length, CancellationToken cancellationToken = default);
    Task<Result<OpenedAttachmentDto>> OpenMessageAttachmentAsync(Guid userId, Guid attachmentId, CancellationToken cancellationToken = default);
    Task<Result<DirectMessageDto>> SendDirectMessageAsync(Guid senderId, SendDirectMessageRequest request, CancellationToken cancellationToken = default);
    Task<Result> ToggleBlockUserAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken = default);
}

public sealed class ForumService(
    ForumDbContext dbContext,
    IUserDirectoryService userDirectory,
    INotificationPublisher notificationPublisher,
    IRealtimeMessagingNotifier realtimeNotifier,
    IObjectStorageService storage,
    IVirusScanner virusScanner,
    IClock clock) : IForumService
{
    private const long MaxAttachmentBytes = 2L * 1024 * 1024;
    private static readonly HashSet<string> AllowedAttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".txt", ".log"
    };
    public async Task<Result<IReadOnlyList<ForumCategory>>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var items = await dbContext.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ForumCategory>>(items);
    }

    public async Task<Result<PagedResponse<ForumTopic>>> ListTopicsAsync(Guid? categoryId, PagedRequest paging, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Topics.AsNoTracking();
        if (categoryId.HasValue) query = query.Where(t => t.CategoryId == categoryId.Value);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.IsPinned)
            .ThenByDescending(t => t.UpdatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);
        return Result.Success(new PagedResponse<ForumTopic>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<ForumTopic>> GetTopicAsync(Guid topicId, CancellationToken cancellationToken = default)
    {
        var topic = await dbContext.Topics
            .Include(t => t.Posts.OrderBy(p => p.CreatedAtUtc))
            .FirstOrDefaultAsync(t => t.Id == topicId, cancellationToken);
        if (topic is null) return Result.Failure<ForumTopic>(Error.NotFound("forum.topic_not_found", "Topic not found."));

        topic.ViewCount++;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(topic);
    }

    public async Task<Result<ForumTopic>> CreateTopicAsync(Guid authorId, CreateForumTopicRequest request, CancellationToken cancellationToken = default)
    {
        var category = await dbContext.Categories.FirstOrDefaultAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (category is null) return Result.Failure<ForumTopic>(Error.NotFound("forum.category_not_found", "Category not found."));

        var user = await userDirectory.GetSummaryAsync(authorId, cancellationToken);
        var topic = new ForumTopic
        {
            CategoryId = request.CategoryId,
            Slug = $"{SlugGenerator.Generate(request.Title)}-{Guid.NewGuid().ToString("N")[..6]}",
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            AuthorUserId = authorId,
            AuthorNameSnapshot = user?.DisplayName ?? "Member"
        };

        dbContext.Topics.Add(topic);
        category.TopicCount++;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(topic);
    }

    public async Task<Result<ForumPost>> ReplyToTopicAsync(Guid topicId, Guid authorId, CreateForumPostRequest request, CancellationToken cancellationToken = default)
    {
        var topic = await dbContext.Topics.FirstOrDefaultAsync(t => t.Id == topicId, cancellationToken);
        if (topic is null) return Result.Failure<ForumPost>(Error.NotFound("forum.topic_not_found", "Topic not found."));
        if (topic.IsLocked) return Result.Failure<ForumPost>(Error.Forbidden("forum.topic_locked", "Topic is locked."));

        var user = await userDirectory.GetSummaryAsync(authorId, cancellationToken);
        var post = new ForumPost
        {
            TopicId = topicId,
            AuthorUserId = authorId,
            AuthorNameSnapshot = user?.DisplayName ?? "Member",
            Body = request.Body.Trim()
        };

        dbContext.Posts.Add(post);
        topic.ReplyCount++;
        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationPublisher.NotifyFollowersAsync(
            FollowTargetType.ForumTopic,
            topicId,
            "forum.reply",
            $"Yeni yanıt: {topic.Title}",
            $"{post.AuthorNameSnapshot} konuya yanıt verdi.",
            $"/forum/topics/{topicId}",
            cancellationToken);

        return Result.Success(post);
    }

    public async Task<Result<IReadOnlyList<UserBadge>>> GetUserBadgesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var badges = await dbContext.Badges.AsNoTracking().Where(b => b.UserId == userId).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<UserBadge>>(badges);
    }

    public async Task<Result<IReadOnlyList<DirectConversation>>> ListConversationsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var conversations = await dbContext.Conversations.AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.CreatedAtUtc))
            .Where(c => c.UserAId == userId || c.UserBId == userId)
            .OrderByDescending(c => c.LastMessageAtUtc)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DirectConversation>>(conversations);
    }

    public async Task<Result<IReadOnlyList<DirectMessageDto>>> GetConversationMessagesAsync(
        Guid userId,
        Guid conversationId,
        string? query,
        CancellationToken cancellationToken = default)
    {
        var conversation = await dbContext.Conversations.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
        if (conversation is null)
        {
            return Result.Failure<IReadOnlyList<DirectMessageDto>>(Error.NotFound("dm.conversation_not_found", "Conversation not found."));
        }

        if (conversation.UserAId != userId && conversation.UserBId != userId)
        {
            return Result.Failure<IReadOnlyList<DirectMessageDto>>(Error.Forbidden("dm.forbidden", "Not a participant in this conversation."));
        }

        var messagesQuery = dbContext.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            messagesQuery = messagesQuery.Where(m => m.Body.ToLower().Contains(term));
        }

        var messages = await messagesQuery.OrderBy(m => m.CreatedAtUtc).ToListAsync(cancellationToken);
        var attachmentIds = messages.Where(m => m.AttachmentId.HasValue).Select(m => m.AttachmentId!.Value).Distinct().ToArray();
        var attachments = attachmentIds.Length == 0
            ? new Dictionary<Guid, DirectMessageAttachment>()
            : await dbContext.Attachments.AsNoTracking()
                .Where(a => attachmentIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, cancellationToken);

        var dtos = messages.Select(m =>
        {
            var attDto = m.AttachmentId.HasValue && attachments.TryGetValue(m.AttachmentId.Value, out var att)
                ? MapAttachment(att)
                : null;
            return MapMessage(m, attDto);
        }).ToList();

        return Result.Success<IReadOnlyList<DirectMessageDto>>(dtos);
    }

    public async Task<Result<int>> MarkConversationReadAsync(
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await dbContext.Conversations.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);
        if (conversation is null)
        {
            return Result.Failure<int>(Error.NotFound("dm.conversation_not_found", "Conversation not found."));
        }

        if (conversation.UserAId != userId && conversation.UserBId != userId)
        {
            return Result.Failure<int>(Error.Forbidden("dm.forbidden", "Not a participant in this conversation."));
        }

        var now = clock.UtcNow;
        var unread = await dbContext.Messages
            .Where(m => m.ConversationId == conversationId && m.SenderUserId != userId && !m.IsRead)
            .ToListAsync(cancellationToken);

        if (unread.Count == 0)
        {
            return Result.Success(0);
        }

        foreach (var msg in unread)
        {
            msg.IsRead = true;
            msg.ReadAtUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var otherUserId = conversation.UserAId == userId ? conversation.UserBId : conversation.UserAId;
        await realtimeNotifier.NotifyMessagesReadAsync(otherUserId, conversationId, userId, now, cancellationToken);

        return Result.Success(unread.Count);
    }

    public async Task<Result<DirectMessageAttachmentDto>> UploadMessageAttachmentAsync(
        Guid userId,
        string fileName,
        string contentType,
        Stream content,
        long length,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (length <= 0 || length > MaxAttachmentBytes)
        {
            return Result.Failure<DirectMessageAttachmentDto>(Error.Validation("dm.attachment_too_large", "Attachment must be between 1 byte and 2 MB."));
        }

        var safeFileName = Path.GetFileName(fileName ?? string.Empty);
        var ext = Path.GetExtension(safeFileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedAttachmentExtensions.Contains(ext))
        {
            return Result.Failure<DirectMessageAttachmentDto>(Error.Validation("dm.attachment_extension_not_allowed", "Attachment extension is not allowed."));
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxAttachmentBytes)
        {
            return Result.Failure<DirectMessageAttachmentDto>(Error.Validation("dm.attachment_too_large", "Attachment exceeds 2 MB limit."));
        }

        buffer.Position = 0;
        var shaHex = Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(buffer, cancellationToken));
        buffer.Position = 0;
        var scan = await virusScanner.ScanAsync(buffer, safeFileName, shaHex, cancellationToken);
        if (scan.Status != FileScanStatus.Clean)
        {
            return Result.Failure<DirectMessageAttachmentDto>(Error.Forbidden("file.infected", scan.Detail));
        }

        buffer.Position = 0;
        var storageKey = $"dm/{userId:N}/{Guid.NewGuid():N}_{safeFileName}";
        var resolvedContentType = ResolveSafeContentType(ext, contentType);
        var stored = await storage.SaveAsync(storageKey, buffer, resolvedContentType, cancellationToken);

        var entity = new DirectMessageAttachment
        {
            UploaderUserId = userId,
            FileName = safeFileName,
            ContentType = resolvedContentType,
            SizeBytes = stored.SizeBytes,
            StorageKey = stored.StorageKey,
            Sha256Hex = stored.Sha256Hex
        };

        dbContext.Attachments.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(MapAttachment(entity));
    }

    public async Task<Result<OpenedAttachmentDto>> OpenMessageAttachmentAsync(
        Guid userId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var attachment = await dbContext.Attachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentId, cancellationToken);
        if (attachment is null)
        {
            return Result.Failure<OpenedAttachmentDto>(Error.NotFound("file.not_found", "Attachment not found."));
        }

        var isAuthorized = attachment.UploaderUserId == userId;
        if (!isAuthorized)
        {
            isAuthorized = await (
                from m in dbContext.Messages.AsNoTracking()
                join c in dbContext.Conversations.AsNoTracking() on m.ConversationId equals c.Id
                where m.AttachmentId == attachmentId && (c.UserAId == userId || c.UserBId == userId)
                select m.Id
            ).AnyAsync(cancellationToken);
        }

        if (!isAuthorized)
        {
            return Result.Failure<OpenedAttachmentDto>(Error.Forbidden("dm.forbidden", "You do not have access to this attachment."));
        }

        var stream = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        if (stream is null)
        {
            return Result.Failure<OpenedAttachmentDto>(Error.NotFound("file.not_found", "Attachment file missing from storage."));
        }

        return Result.Success(new OpenedAttachmentDto(stream, attachment.FileName, attachment.ContentType));
    }

    public async Task<Result<DirectMessageDto>> SendDirectMessageAsync(Guid senderId, SendDirectMessageRequest request, CancellationToken cancellationToken = default)
    {
        if (senderId == request.RecipientUserId || (string.IsNullOrWhiteSpace(request.Body) && !request.AttachmentId.HasValue))
        {
            return Result.Failure<DirectMessageDto>(Error.Validation("validation.failed", "Invalid message request."));
        }

        var isBlocked = await dbContext.Blocks.AnyAsync(
            b => (b.BlockerUserId == request.RecipientUserId && b.BlockedUserId == senderId)
                || (b.BlockerUserId == senderId && b.BlockedUserId == request.RecipientUserId),
            cancellationToken);
        if (isBlocked)
        {
            return Result.Failure<DirectMessageDto>(Error.Forbidden("dm.blocked", "Cannot message this user."));
        }

        DirectMessageAttachmentDto? attachmentDto = null;
        if (request.AttachmentId.HasValue)
        {
            var att = await dbContext.Attachments.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == request.AttachmentId.Value && a.UploaderUserId == senderId, cancellationToken);
            if (att is null)
            {
                return Result.Failure<DirectMessageDto>(Error.NotFound("dm.attachment_not_found", "Attachment not found."));
            }

            attachmentDto = MapAttachment(att);
        }

        var (userA, userB) = senderId.CompareTo(request.RecipientUserId) < 0
            ? (senderId, request.RecipientUserId)
            : (request.RecipientUserId, senderId);

        var conversation = await dbContext.Conversations
            .FirstOrDefaultAsync(c => c.UserAId == userA && c.UserBId == userB, cancellationToken);
        if (conversation is null)
        {
            conversation = new DirectConversation { UserAId = userA, UserBId = userB };
            dbContext.Conversations.Add(conversation);
        }

        var sender = await userDirectory.GetSummaryAsync(senderId, cancellationToken);
        var message = new DirectMessage
        {
            ConversationId = conversation.Id,
            SenderUserId = senderId,
            SenderNameSnapshot = sender?.DisplayName ?? "Member",
            Body = request.Body?.Trim() ?? string.Empty,
            AttachmentId = request.AttachmentId
        };

        conversation.LastMessageAtUtc = clock.UtcNow;
        dbContext.Messages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);

        var dto = MapMessage(message, attachmentDto);
        await realtimeNotifier.NotifyDirectMessageAsync(request.RecipientUserId, dto, cancellationToken);

        var preview = string.IsNullOrWhiteSpace(message.Body) ? "[Ek dosya]" : message.Body;
        await notificationPublisher.PublishAsync(
            new SendNotificationDto(
                request.RecipientUserId,
                "dm.received",
                $"Yeni mesaj: {message.SenderNameSnapshot}",
                preview.Length > 120 ? preview[..120] : preview,
                "/messages"),
            cancellationToken);

        return Result.Success(dto);
    }

    private static DirectMessageAttachmentDto MapAttachment(DirectMessageAttachment a) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, $"/api/v1/messages/attachments/{a.Id}");

    private static DirectMessageDto MapMessage(DirectMessage m, DirectMessageAttachmentDto? att) =>
        new(m.Id, m.ConversationId, m.SenderUserId, m.SenderNameSnapshot, m.Body, m.IsRead, m.ReadAtUtc, att, m.CreatedAtUtc);

    private static string ResolveSafeContentType(string ext, string? rawContentType) =>
        ext.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".txt" or ".log" => "text/plain",
            _ => string.IsNullOrWhiteSpace(rawContentType) ? "application/octet-stream" : rawContentType
        };

    public async Task<Result> ToggleBlockUserAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.Blocks.FirstOrDefaultAsync(
            b => b.BlockerUserId == blockerId && b.BlockedUserId == blockedId, cancellationToken);
        if (existing is not null)
        {
            dbContext.Blocks.Remove(existing);
        }
        else
        {
            dbContext.Blocks.Add(new UserBlock { BlockerUserId = blockerId, BlockedUserId = blockedId });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public static class ForumModuleExtensions
{
    public static IServiceCollection AddForumModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<ForumDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Forum));
        services.AddScoped<IForumService, ForumService>();
        return services;
    }

    public static RouteGroupBuilder MapForumEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var forum = api.MapGroup("/forum").WithTags("Forum & Messaging");

        forum.MapGet("/categories", async (IForumService service, CancellationToken ct) =>
        {
            var result = await service.ListCategoriesAsync(ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        forum.MapGet("/topics", async (Guid? categoryId, int? page, int? pageSize, IForumService service, CancellationToken ct) =>
        {
            var result = await service.ListTopicsAsync(categoryId, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        forum.MapGet("/topics/{topicId:guid}", async (Guid topicId, IForumService service, CancellationToken ct) =>
        {
            var result = await service.GetTopicAsync(topicId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        forum.MapPost("/topics", async (CreateForumTopicRequest request, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.CreateTopicAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/forum/topics/{result.Value.Id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        forum.MapPost("/topics/{topicId:guid}/posts", async (Guid topicId, CreateForumPostRequest request, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ReplyToTopicAsync(topicId, user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/forum/topics/{topicId}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        forum.MapGet("/users/{userId:guid}/badges", async (Guid userId, IForumService service, CancellationToken ct) =>
        {
            var result = await service.GetUserBadgesAsync(userId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        var messages = api.MapGroup("/messages").WithTags("Forum & Messaging").RequireAuthorization();

        messages.MapGet("/conversations", async (ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ListConversationsAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        messages.MapGet("/conversations/{conversationId:guid}", async (Guid conversationId, string? q, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetConversationMessagesAsync(user.UserId.Value, conversationId, q, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        messages.MapPost("/conversations/{conversationId:guid}/read", async (Guid conversationId, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.MarkConversationReadAsync(user.UserId.Value, conversationId, ct);
            return result.IsSuccess ? Results.Ok(new { markedCount = result.Value }) : mapResult(result);
        });

        messages.MapPost("/upload", async (IFormFile file, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            await using var stream = file.OpenReadStream();
            var result = await service.UploadMessageAttachmentAsync(user.UserId.Value, file.FileName, file.ContentType, stream, file.Length, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/messages/attachments/{result.Value.Id}", result.Value) : mapResult(result);
        }).DisableAntiforgery();

        messages.MapGet("/attachments/{attachmentId:guid}", async (Guid attachmentId, HttpContext httpContext, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.OpenMessageAttachmentAsync(user.UserId.Value, attachmentId, ct);
            if (!result.IsSuccess)
            {
                return mapResult(result);
            }

            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(result.Value.Stream, result.Value.ContentType, result.Value.FileName);
        });

        messages.MapPost("/", async (SendDirectMessageRequest request, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.SendDirectMessageAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/messages/conversations/{result.Value.ConversationId}", result.Value) : mapResult(result);
        });

        messages.MapPost("/block/{targetUserId:guid}", async (Guid targetUserId, ICurrentUser user, IForumService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.ToggleBlockUserAsync(user.UserId.Value, targetUserId, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        return api;
    }
}
