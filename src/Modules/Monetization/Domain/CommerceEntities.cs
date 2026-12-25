using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Monetization.Domain;

public enum OrderStatus
{
    Pending = 1,
    Paid = 2,
    Failed = 3,
    Refunded = 4,
    Cancelled = 5
}

public enum OrderItemType
{
    Mod = 1,
    ModPack = 2,
    SubscriptionPlan = 3
}

public enum WalletTransactionType
{
    SaleCredit = 1,
    PayoutRequest = 2,
    PayoutRejectedRefund = 3,
    RefundClawback = 4
}

public enum PayoutStatus
{
    None = 0,
    Pending = 1,
    Paid = 2,
    Rejected = 3
}

public sealed class ModPack : Entity
{
    public Guid CreatorUserId { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public string GameSlug { get; set; } = string.Empty;
    public int DiscountPercent { get; set; }
    public long PriceCents { get; set; }
    public bool IsPublished { get; set; } = true;
    public ICollection<ModPackItem> Items { get; set; } = [];
}

public sealed class ModPackItem : Entity
{
    public Guid ModPackId { get; set; }
    public Guid ModId { get; set; }
}

public sealed class PromoCode : Entity
{
    public string Code { get; set; } = string.Empty;
    public int DiscountPercent { get; set; }
    public int? MaxUses { get; set; }
    public int UsedCount { get; set; }
    public DateTimeOffset? ExpiresAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Order : Entity
{
    public Guid UserId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public string Currency { get; set; } = "USD";
    public long SubtotalCents { get; set; }
    public long DiscountCents { get; set; }
    public long TotalCents { get; set; }
    public long PlatformFeeCents { get; set; }
    public long CreatorShareTotalCents { get; set; }
    public Guid? PromoCodeId { get; set; }
    public string? PromoCodeSnapshot { get; set; }
    public string PaymentProvider { get; set; } = "Demo";
    public string? PaymentReference { get; set; }
    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
    public DateTimeOffset? RefundedAtUtc { get; set; }
    public string? RefundReason { get; set; }
    public ICollection<OrderItem> Items { get; set; } = [];
}

public sealed class OrderItem : Entity
{
    public Guid OrderId { get; set; }
    public OrderItemType ItemType { get; set; }
    public Guid ReferenceId { get; set; }
    public string TitleSnapshot { get; set; } = string.Empty;
    public Guid CreatorUserId { get; set; }
    public long UnitPriceCents { get; set; }
    public long NetPriceCents { get; set; }
    public long CreatorShareCents { get; set; }
    public long PlatformFeeCents { get; set; }
}

public sealed class UserLibrary : Entity
{
    public Guid UserId { get; set; }
    public Guid ModId { get; set; }
    public Guid OrderId { get; set; }
    public DateTimeOffset PurchasedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public bool IsRevoked { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
}

public sealed class CreatorWallet : Entity
{
    public Guid CreatorUserId { get; set; }
    public long AvailableBalanceCents { get; set; }
    public long PendingPayoutCents { get; set; }
    public long TotalEarnedCents { get; set; }
    public long TotalPaidOutCents { get; set; }
    public long RowVersion { get; set; } = 1;
}

public sealed class WalletTransaction : Entity
{
    public Guid CreatorUserId { get; set; }
    public WalletTransactionType Type { get; set; }
    public long AmountCents { get; set; }
    public long BalanceAfterCents { get; set; }
    public Guid? OrderId { get; set; }
    public PayoutStatus PayoutStatus { get; set; } = PayoutStatus.None;
    public string? PayoutDestination { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public string? ResolutionNote { get; set; }
}

public sealed record OrderPaidIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid OrderId,
    string OrderNumber,
    Guid BuyerUserId,
    long TotalCents,
    string Currency) : IIntegrationEvent
{
    public const string TypeName = "monetization.order.paid.v1";
    public string EventType => TypeName;
}

public sealed record OrderRefundedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAtUtc,
    Guid OrderId,
    string OrderNumber,
    Guid BuyerUserId,
    long TotalCents,
    string Currency,
    string Reason) : IIntegrationEvent
{
    public const string TypeName = "monetization.order.refunded.v1";
    public string EventType => TypeName;
}
