using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Monetization.Domain;
using ModForge.Modules.Monetization.Infrastructure;
using ModForge.Platform.Email;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;
using ModForge.SharedKernel.Text;

namespace ModForge.Modules.Monetization.Application;

public static class RevenueSplitHelper
{
    public static (long CreatorShareCents, long PlatformFeeCents) Split(long amountCents, int creatorSharePercent)
    {
        if (amountCents <= 0)
        {
            return (0, 0);
        }

        var clamped = Math.Clamp(creatorSharePercent, 0, 100);
        var creatorShare = (amountCents * clamped) / 100;
        var platformFee = amountCents - creatorShare;
        return (creatorShare, platformFee);
    }

    public static IReadOnlyList<long> DistributeDiscount(IReadOnlyList<long> unitPricesCents, long totalDiscountCents)
    {
        if (unitPricesCents.Count == 0 || totalDiscountCents <= 0)
        {
            return [.. unitPricesCents];
        }

        var subtotal = unitPricesCents.Sum();
        if (subtotal <= 0)
        {
            return [.. unitPricesCents];
        }

        var clampedDiscount = Math.Min(totalDiscountCents, subtotal);
        var allocated = new long[unitPricesCents.Count];
        long distributedDiscount = 0;

        for (var i = 0; i < unitPricesCents.Count; i++)
        {
            long itemDiscount;
            if (i == unitPricesCents.Count - 1)
            {
                itemDiscount = clampedDiscount - distributedDiscount;
            }
            else
            {
                itemDiscount = (clampedDiscount * unitPricesCents[i]) / subtotal;
            }

            itemDiscount = Math.Clamp(itemDiscount, 0, unitPricesCents[i]);
            distributedDiscount += itemDiscount;
            allocated[i] = unitPricesCents[i] - itemDiscount;
        }

        return allocated;
    }
}

public sealed record CheckoutCartItemRequest(OrderItemType ItemType, Guid ReferenceId);

public sealed record CheckoutPayRequest(
    IReadOnlyList<CheckoutCartItemRequest> Items,
    string CardNumber,
    string CardHolder,
    string Expiry,
    string Cvv,
    string? PromoCode = null,
    string? IdempotencyKey = null);

public sealed record OrderItemResponse(
    Guid Id,
    OrderItemType ItemType,
    Guid ReferenceId,
    string TitleSnapshot,
    Guid CreatorUserId,
    long UnitPriceCents,
    long NetPriceCents,
    long CreatorShareCents,
    long PlatformFeeCents);

public sealed record OrderResponse(
    Guid Id,
    Guid UserId,
    string OrderNumber,
    OrderStatus Status,
    string Currency,
    long SubtotalCents,
    long DiscountCents,
    long TotalCents,
    long PlatformFeeCents,
    long CreatorShareTotalCents,
    string? PromoCode,
    string PaymentProvider,
    string? PaymentReference,
    string? CardBrand,
    string? CardLast4,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? RefundedAtUtc,
    string? RefundReason,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<OrderItemResponse> Items);

public sealed record PromoValidationResponse(
    bool IsValid,
    string Code,
    int DiscountPercent,
    long DiscountCents,
    long TotalAfterDiscountCents,
    string? ErrorMessage);

public sealed record CheckCompatibilityRequest(
    IReadOnlyList<Guid> ModIds,
    string? GameVersion = null);

public sealed record CompatibilityIssueDto(
    string IssueType,
    Guid ModId,
    string ModTitle,
    string Message,
    Guid? RelatedModId = null);

public sealed record CompatibilityReportResponse(
    bool IsCompatible,
    IReadOnlyList<CompatibilityIssueDto> Conflicts,
    IReadOnlyList<CompatibilityIssueDto> MissingDependencies,
    IReadOnlyList<CompatibilityIssueDto> VersionMismatches);

public sealed record UserLibraryItemResponse(
    Guid Id,
    Guid ModId,
    string? GameSlug,
    string? ModSlug,
    string? Title,
    string? ThumbnailUrl,
    Guid OrderId,
    DateTimeOffset PurchasedAtUtc,
    bool IsRevoked,
    DateTimeOffset? RevokedAtUtc);

public sealed record ModPackItemDetailDto(Guid ModId, string Slug, string GameSlug, string Title, string? ThumbnailUrl, long PriceCents);

public sealed record ModPackResponse(
    Guid Id,
    Guid CreatorUserId,
    string Slug,
    string Title,
    string Description,
    string? ThumbnailUrl,
    string GameSlug,
    int DiscountPercent,
    long PriceCents,
    bool IsPublished,
    IReadOnlyList<ModPackItemDetailDto> Items,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record SaveModPackRequest(
    string Title,
    string Description,
    string? ThumbnailUrl,
    string GameSlug,
    int DiscountPercent,
    long PriceCents,
    bool IsPublished,
    IReadOnlyList<Guid> ModIds);

public sealed record RefundOrderRequest(string Reason);

public sealed record CreatorWalletSummaryResponse(
    long AvailableBalanceCents,
    long PendingPayoutCents,
    long TotalEarnedCents,
    long TotalPaidOutCents,
    long MinPayoutCents,
    string Currency,
    IReadOnlyList<WalletTransactionResponse> RecentTransactions);

public sealed record WalletTransactionResponse(
    Guid Id,
    Guid CreatorUserId,
    WalletTransactionType Type,
    long AmountCents,
    long BalanceAfterCents,
    Guid? OrderId,
    PayoutStatus PayoutStatus,
    string? PayoutDestination,
    string Description,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolutionNote,
    DateTimeOffset CreatedAtUtc);

public sealed record RequestPayoutRequest(long AmountCents, string Destination);
public sealed record ResolvePayoutRequest(bool Approve, string? Note);

public sealed record DailyRevenuePoint(DateOnly Date, long GrossCents, long CreatorShareCents, int SaleCount);
public sealed record TopModRevenueDto(Guid ModId, string Title, long CreatorShareCents, int SaleCount);
public sealed record CreatorAnalyticsResponse(
    int Days,
    long PeriodGrossCents,
    long PeriodCreatorShareCents,
    int PeriodSaleCount,
    IReadOnlyList<DailyRevenuePoint> DailySeries,
    IReadOnlyList<TopModRevenueDto> TopMods);

public sealed record SavePromoCodeRequest(string Code, int DiscountPercent, int? MaxUses, DateTimeOffset? ExpiresAtUtc, bool IsActive = true);
public sealed record PromoCodeResponse(Guid Id, string Code, int DiscountPercent, int? MaxUses, int UsedCount, DateTimeOffset? ExpiresAtUtc, bool IsActive, DateTimeOffset CreatedAtUtc);

public sealed record OrderReceiptFileResult(string FileName, string ContentType, byte[] Content);

public static class OrderReceiptFormatter
{
    public static string FormatText(OrderResponse order)
    {
        ArgumentNullException.ThrowIfNull(order);

        var sb = new StringBuilder();
        sb.AppendLine("ModForge Order Receipt & License");
        sb.AppendLine("================================");
        sb.AppendLine($"Order Number: {order.OrderNumber}");
        sb.AppendLine($"Status: {order.Status}");
        sb.AppendLine($"Buyer User ID: {order.UserId}");
        sb.AppendLine($"Paid At (UTC): {(order.PaidAtUtc.HasValue ? order.PaidAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : "N/A")}");
        sb.AppendLine($"Payment Card: {FormatCard(order.CardBrand, order.CardLast4)}");
        sb.AppendLine($"Payment Reference: {order.PaymentReference ?? "N/A"}");
        sb.AppendLine($"Promo Code: {order.PromoCode ?? "None"}");
        sb.AppendLine($"Subtotal: {FormatAmount(order.SubtotalCents, order.Currency)} ({order.SubtotalCents} cents)");
        sb.AppendLine($"Discount: {FormatAmount(order.DiscountCents, order.Currency)} ({order.DiscountCents} cents)");
        sb.AppendLine($"Total: {FormatAmount(order.TotalCents, order.Currency)} ({order.TotalCents} cents)");
        sb.AppendLine();
        sb.AppendLine("Purchased Items");
        sb.AppendLine("---------------");

        for (var i = 0; i < order.Items.Count; i++)
        {
            var item = order.Items[i];
            sb.AppendLine($"[{i + 1:D2}] {item.TitleSnapshot}");
            sb.AppendLine($"     Item Type: {item.ItemType}");
            sb.AppendLine($"     ModId: {item.ReferenceId}");
            sb.AppendLine($"     Unit Price: {FormatAmount(item.UnitPriceCents, order.Currency)} ({item.UnitPriceCents} cents)");
            sb.AppendLine($"     Discounted Price: {FormatAmount(item.NetPriceCents, order.Currency)} ({item.NetPriceCents} cents)");
        }

        sb.AppendLine();
        sb.AppendLine("License Notice");
        sb.AppendLine("--------------");

        if (order.Status == OrderStatus.Refunded)
        {
            sb.AppendLine("LICENSE REVOKED: This order has been refunded and all associated download licenses are revoked.");
            if (order.RefundedAtUtc.HasValue)
            {
                sb.AppendLine($"Refunded At (UTC): {order.RefundedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture)}");
            }

            if (!string.IsNullOrWhiteSpace(order.RefundReason))
            {
                sb.AppendLine($"Refund Reason: {order.RefundReason}");
            }
        }
        else if (order.Status == OrderStatus.Paid)
        {
            sb.AppendLine("Personal, non-transferable license granted to the buyer above for the listed items on ModForge.");
        }
        else
        {
            sb.AppendLine($"No active license granted while order status is '{order.Status}'.");
        }

        return sb.ToString();
    }

    private static string FormatCard(string? brand, string? last4)
    {
        if (string.IsNullOrWhiteSpace(brand) && string.IsNullOrWhiteSpace(last4))
        {
            return "N/A";
        }

        return $"{brand ?? "Card"} **** {last4 ?? "????"}";
    }

    private static string FormatAmount(long cents, string currency) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}", cents / 100.0m, currency);
}

public interface ICommerceService
{
    Task<Result<PromoValidationResponse>> ValidatePromoAsync(string code, long subtotalCents, CancellationToken cancellationToken = default);
    Task<Result<CompatibilityReportResponse>> CheckCompatibilityAsync(Guid? userId, CheckCompatibilityRequest request, CancellationToken cancellationToken = default);
    Task<Result<OrderResponse>> CheckoutPayAsync(Guid userId, CheckoutPayRequest request, string? headerIdempotencyKey, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<OrderResponse>>> ListMyOrdersAsync(Guid userId, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<OrderReceiptFileResult>> BuildReceiptAsync(Guid orderId, Guid requesterUserId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<UserLibraryItemResponse>>> ListMyLibraryAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<ModPackResponse>>> ListModPacksAsync(string? gameSlug, bool includeUnpublished, CancellationToken cancellationToken = default);
    Task<Result<ModPackResponse>> GetModPackAsync(Guid packId, CancellationToken cancellationToken = default);
    Task<Result<ModPackResponse>> CreateModPackAsync(Guid creatorUserId, bool isAdmin, SaveModPackRequest request, CancellationToken cancellationToken = default);
    Task<Result<ModPackResponse>> UpdateModPackAsync(Guid packId, Guid userId, bool isAdmin, SaveModPackRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteModPackAsync(Guid packId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<OrderResponse>>> AdminListOrdersAsync(OrderStatus? status, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<OrderResponse>> AdminRefundOrderAsync(Guid adminUserId, Guid orderId, RefundOrderRequest request, CancellationToken cancellationToken = default);
}

public interface ICreatorWalletService
{
    Task<Result<CreatorWalletSummaryResponse>> GetWalletSummaryAsync(Guid creatorUserId, CancellationToken cancellationToken = default);
    Task<Result<WalletTransactionResponse>> RequestPayoutAsync(Guid creatorUserId, RequestPayoutRequest request, CancellationToken cancellationToken = default);
    Task<Result<CreatorAnalyticsResponse>> GetAnalyticsAsync(Guid creatorUserId, int days, CancellationToken cancellationToken = default);
    Task<Result<PagedResponse<WalletTransactionResponse>>> AdminListPayoutsAsync(PayoutStatus? status, PagedRequest paging, CancellationToken cancellationToken = default);
    Task<Result<WalletTransactionResponse>> AdminResolvePayoutAsync(Guid adminUserId, Guid transactionId, ResolvePayoutRequest request, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<PromoCodeResponse>>> AdminListPromosAsync(CancellationToken cancellationToken = default);
    Task<Result<PromoCodeResponse>> AdminCreatePromoAsync(SavePromoCodeRequest request, CancellationToken cancellationToken = default);
    Task<Result<PromoCodeResponse>> AdminUpdatePromoAsync(Guid promoId, SavePromoCodeRequest request, CancellationToken cancellationToken = default);
    Task<Result> AdminDeletePromoAsync(Guid promoId, CancellationToken cancellationToken = default);
}

public sealed class CommerceService(
    MonetizationDbContext dbContext,
    IModLookupService modLookup,
    IUserDirectoryService userDirectory,
    IPaymentGateway paymentGateway,
    IOutboxWriter outboxWriter,
    IEmailSender emailSender,
    IOptions<MonetizationOptions> options,
    IClock clock,
    IActivityAuditService? activityAudit = null) : ICommerceService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    public async Task<Result<PromoValidationResponse>> ValidatePromoAsync(
        string code,
        long subtotalCents,
        CancellationToken cancellationToken = default)
    {
        var normalized = code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return Result.Success(new PromoValidationResponse(false, string.Empty, 0, 0, Math.Max(0, subtotalCents), "Promo code is required."));
        }

        var promo = await dbContext.PromoCodes.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == normalized, cancellationToken);
        if (promo is null || !promo.IsActive)
        {
            return Result.Success(new PromoValidationResponse(false, normalized, 0, 0, Math.Max(0, subtotalCents), "Promo code is invalid or inactive."));
        }

        if (promo.ExpiresAtUtc.HasValue && promo.ExpiresAtUtc.Value <= clock.UtcNow)
        {
            return Result.Success(new PromoValidationResponse(false, normalized, promo.DiscountPercent, 0, Math.Max(0, subtotalCents), "Promo code has expired."));
        }

        if (promo.MaxUses.HasValue && promo.UsedCount >= promo.MaxUses.Value)
        {
            return Result.Success(new PromoValidationResponse(false, normalized, promo.DiscountPercent, 0, Math.Max(0, subtotalCents), "Promo code usage limit reached."));
        }

        var safeSubtotal = Math.Max(0, subtotalCents);
        var discountCents = (safeSubtotal * promo.DiscountPercent) / 100;
        var total = Math.Max(0, safeSubtotal - discountCents);
        return Result.Success(new PromoValidationResponse(true, promo.Code, promo.DiscountPercent, discountCents, total, null));
    }

    public async Task<Result<CompatibilityReportResponse>> CheckCompatibilityAsync(
        Guid? userId,
        CheckCompatibilityRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requestedIds = (request.ModIds ?? []).Distinct().ToArray();
        if (requestedIds.Length == 0)
        {
            return Result.Success(new CompatibilityReportResponse(true, [], [], []));
        }

        var ownedIds = userId.HasValue
            ? await dbContext.UserLibraries.AsNoTracking()
                .Where(l => l.UserId == userId.Value && !l.IsRevoked)
                .Select(l => l.ModId)
                .ToListAsync(cancellationToken)
            : [];

        var allSelectedSet = requestedIds.Concat(ownedIds).ToHashSet();
        var compatData = await modLookup.GetCompatibilityDataAsync(requestedIds, cancellationToken);
        var lookupById = compatData.ToDictionary(x => x.ModId);

        var conflicts = new List<CompatibilityIssueDto>();
        var missingDeps = new List<CompatibilityIssueDto>();
        var versionMismatches = new List<CompatibilityIssueDto>();

        var requestedVersion = request.GameVersion?.Trim();
        foreach (var mod in compatData)
        {
            foreach (var conflict in mod.Conflicts)
            {
                if (conflict.ConflictingModId.HasValue && allSelectedSet.Contains(conflict.ConflictingModId.Value))
                {
                    var relatedTitle = lookupById.TryGetValue(conflict.ConflictingModId.Value, out var other) ? other.Title : conflict.ConflictingModId.Value.ToString();
                    conflicts.Add(new CompatibilityIssueDto(
                        "conflict", mod.ModId, mod.Title,
                        $"Conflicts with '{relatedTitle}': {conflict.Reason}",
                        conflict.ConflictingModId));
                }
                else if (!string.IsNullOrWhiteSpace(conflict.ExternalName))
                {
                    conflicts.Add(new CompatibilityIssueDto(
                        "external_conflict", mod.ModId, mod.Title,
                        $"Potential external conflict with '{conflict.ExternalName}': {conflict.Reason}"));
                }
            }

            foreach (var dep in mod.Dependencies.Where(d => d.Type == DependencyType.Required))
            {
                if (dep.RequiredModId.HasValue && !allSelectedSet.Contains(dep.RequiredModId.Value))
                {
                    missingDeps.Add(new CompatibilityIssueDto(
                        "missing_dependency", mod.ModId, mod.Title,
                        $"Requires mod {dep.RequiredModId.Value}" + (string.IsNullOrWhiteSpace(dep.Notes) ? string.Empty : $" ({dep.Notes})"),
                        dep.RequiredModId));
                }
                else if (!dep.RequiredModId.HasValue && !string.IsNullOrWhiteSpace(dep.ExternalName))
                {
                    missingDeps.Add(new CompatibilityIssueDto(
                        "external_dependency", mod.ModId, mod.Title,
                        $"External requirement: {dep.ExternalName}" + (string.IsNullOrWhiteSpace(dep.Notes) ? string.Empty : $" ({dep.Notes})")));
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedVersion)
                && mod.CompatibleGameVersions.Count > 0
                && !mod.CompatibleGameVersions.Contains(requestedVersion, StringComparer.OrdinalIgnoreCase))
            {
                versionMismatches.Add(new CompatibilityIssueDto(
                    "version_mismatch", mod.ModId, mod.Title,
                    $"Mod supports [{string.Join(", ", mod.CompatibleGameVersions)}], selected game version is '{requestedVersion}'."));
            }
        }

        var isCompatible = conflicts.Count == 0 && missingDeps.Count == 0 && versionMismatches.Count == 0;
        return Result.Success(new CompatibilityReportResponse(isCompatible, conflicts, missingDeps, versionMismatches));
    }

    public async Task<Result<OrderResponse>> CheckoutPayAsync(
        Guid userId,
        CheckoutPayRequest request,
        string? headerIdempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Items is null || request.Items.Count == 0)
        {
            return Result.Failure<OrderResponse>(Error.Validation("monetization.empty_cart", "Cart must contain at least one item."));
        }

        var idempotencyKey = NormalizeIdempotencyKey(headerIdempotencyKey ?? request.IdempotencyKey);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existingOrder = await dbContext.Orders
                .AsNoTracking()
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.IdempotencyKey == idempotencyKey && o.UserId == userId, cancellationToken);
            if (existingOrder is not null)
            {
                return Result.Success(MapOrder(existingOrder));
            }
        }

        var distinctCart = request.Items.Distinct().ToList();
        var modItemIds = distinctCart.Where(i => i.ItemType == OrderItemType.Mod).Select(i => i.ReferenceId).Distinct().ToArray();
        var packItemIds = distinctCart.Where(i => i.ItemType == OrderItemType.ModPack).Select(i => i.ReferenceId).Distinct().ToArray();
        var planItemIds = distinctCart.Where(i => i.ItemType == OrderItemType.SubscriptionPlan).Select(i => i.ReferenceId).Distinct().ToArray();

        var modsLookup = await modLookup.GetByIdsAsync(modItemIds, cancellationToken);
        var packs = packItemIds.Length == 0
            ? []
            : await dbContext.ModPacks.Include(p => p.Items)
                .Where(p => packItemIds.Contains(p.Id) && p.IsPublished)
                .ToListAsync(cancellationToken);
        var plansLookup = planItemIds.Length == 0
            ? new Dictionary<Guid, SubscriptionPlan>()
            : await dbContext.Plans.AsNoTracking()
                .Where(p => planItemIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);

        var ownedModIds = (await dbContext.UserLibraries.AsNoTracking()
            .Where(l => l.UserId == userId && !l.IsRevoked)
            .Select(l => l.ModId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var pendingItems = new List<(OrderItemType Type, Guid RefId, string Title, Guid CreatorId, long UnitPriceCents, IReadOnlyList<Guid> GrantModIds)>();
        var grantedPlanIds = new List<Guid>();

        foreach (var item in distinctCart)
        {
            if (item.ItemType == OrderItemType.Mod)
            {
                if (!modsLookup.TryGetValue(item.ReferenceId, out var mod) || !mod.IsPublished || mod.IsQuarantined)
                {
                    return Result.Failure<OrderResponse>(Error.NotFound("mod.not_found", $"Mod {item.ReferenceId} not found."));
                }

                if (!mod.IsPaid || mod.PriceCents <= 0)
                {
                    return Result.Failure<OrderResponse>(Error.Validation("monetization.mod_is_free", $"Mod '{mod.Title}' is free and does not require checkout."));
                }

                if (ownedModIds.Contains(mod.Id))
                {
                    return Result.Failure<OrderResponse>(Error.Conflict("monetization.already_owned", $"You already own '{mod.Title}'."));
                }

                pendingItems.Add((OrderItemType.Mod, mod.Id, mod.Title, mod.PrimaryAuthorId, mod.PriceCents, [mod.Id]));
            }
            else if (item.ItemType == OrderItemType.ModPack)
            {
                var pack = packs.FirstOrDefault(p => p.Id == item.ReferenceId);
                if (pack is null)
                {
                    return Result.Failure<OrderResponse>(Error.NotFound("monetization.pack_not_found", $"ModPack {item.ReferenceId} not found."));
                }

                var grantMods = pack.Items.Select(pi => pi.ModId).Distinct().ToList();
                if (grantMods.Count > 0 && grantMods.All(ownedModIds.Contains))
                {
                    return Result.Failure<OrderResponse>(Error.Conflict("monetization.already_owned", $"You already own all mods in '{pack.Title}'."));
                }

                pendingItems.Add((OrderItemType.ModPack, pack.Id, pack.Title, pack.CreatorUserId, pack.PriceCents, grantMods));
            }
            else if (item.ItemType == OrderItemType.SubscriptionPlan)
            {
                if (!plansLookup.TryGetValue(item.ReferenceId, out var plan))
                {
                    return Result.Failure<OrderResponse>(Error.NotFound("monetization.plan_not_found", $"Subscription plan {item.ReferenceId} not found."));
                }

                if (plan.MonthlyPriceCents <= 0)
                {
                    return Result.Failure<OrderResponse>(Error.Validation("monetization.plan_is_free", $"Plan '{plan.NameTr}' is free and does not require checkout."));
                }

                grantedPlanIds.Add(plan.Id);
                pendingItems.Add((OrderItemType.SubscriptionPlan, plan.Id, $"{plan.NameTr} (1 Ay)", Guid.Empty, plan.MonthlyPriceCents, Array.Empty<Guid>()));
            }
            else
            {
                return Result.Failure<OrderResponse>(Error.Validation("monetization.invalid_item_type", $"Unsupported order item type '{item.ItemType}'."));
            }
        }

        var subtotalCents = pendingItems.Sum(x => x.UnitPriceCents);
        var now = clock.UtcNow;
        PromoCode? appliedPromo = null;
        long discountCents = 0;

        if (!string.IsNullOrWhiteSpace(request.PromoCode))
        {
            var codeNorm = request.PromoCode.Trim().ToUpperInvariant();
            var candidatePromo = await dbContext.PromoCodes.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Code == codeNorm, cancellationToken);
            if (candidatePromo is null || !candidatePromo.IsActive)
            {
                return Result.Failure<OrderResponse>(Error.Validation("monetization.promo_invalid", "Promo code is invalid or inactive."));
            }

            if (candidatePromo.ExpiresAtUtc.HasValue && candidatePromo.ExpiresAtUtc.Value <= now)
            {
                return Result.Failure<OrderResponse>(Error.Validation("monetization.promo_expired", "Promo code has expired."));
            }

            var updatedRows = await dbContext.PromoCodes
                .Where(p => p.Id == candidatePromo.Id
                    && p.IsActive
                    && (p.ExpiresAtUtc == null || p.ExpiresAtUtc > now)
                    && (p.MaxUses == null || p.UsedCount < p.MaxUses))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.UsedCount, p => p.UsedCount + 1), cancellationToken);

            if (updatedRows == 0)
            {
                return Result.Failure<OrderResponse>(Error.Conflict("monetization.promo_exhausted", "Promo code usage limit has been reached."));
            }

            appliedPromo = candidatePromo;
            discountCents = (subtotalCents * candidatePromo.DiscountPercent) / 100;
        }

        var totalCents = Math.Max(0, subtotalCents - discountCents);
        var orderNumber = $"MF-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        var chargeResult = await paymentGateway.ChargeAsync(
            new PaymentChargeRequest(
                orderNumber,
                totalCents,
                options.Value.Currency,
                request.CardNumber,
                request.CardHolder,
                request.Expiry,
                request.Cvv),
            cancellationToken);

        var order = new Order
        {
            UserId = userId,
            OrderNumber = orderNumber,
            IdempotencyKey = idempotencyKey,
            Currency = options.Value.Currency,
            SubtotalCents = subtotalCents,
            DiscountCents = discountCents,
            TotalCents = totalCents,
            PromoCodeId = appliedPromo?.Id,
            PromoCodeSnapshot = appliedPromo?.Code,
            PaymentProvider = paymentGateway.ProviderName,
            CardBrand = chargeResult.CardBrand,
            CardLast4 = chargeResult.CardLast4
        };
        order.Touch(now);

        var netPrices = RevenueSplitHelper.DistributeDiscount(pendingItems.Select(x => x.UnitPriceCents).ToList(), discountCents);
        long platformTotal = 0;
        long creatorTotal = 0;

        for (var i = 0; i < pendingItems.Count; i++)
        {
            var entry = pendingItems[i];
            var net = netPrices[i];
            var (creatorShare, platformFee) = entry.Type == OrderItemType.SubscriptionPlan
                ? (0L, net)
                : RevenueSplitHelper.Split(net, options.Value.CreatorSharePercent);
            creatorTotal += creatorShare;
            platformTotal += platformFee;

            order.Items.Add(new OrderItem
            {
                OrderId = order.Id,
                ItemType = entry.Type,
                ReferenceId = entry.RefId,
                TitleSnapshot = entry.Title,
                CreatorUserId = entry.CreatorId,
                UnitPriceCents = entry.UnitPriceCents,
                NetPriceCents = net,
                CreatorShareCents = creatorShare,
                PlatformFeeCents = platformFee
            });
        }

        order.PlatformFeeCents = platformTotal;
        order.CreatorShareTotalCents = creatorTotal;

        if (!chargeResult.IsSuccess)
        {
            if (appliedPromo is not null)
            {
                await dbContext.PromoCodes
                    .Where(p => p.Id == appliedPromo.Id && p.UsedCount > 0)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.UsedCount, p => p.UsedCount - 1), cancellationToken);
            }

            order.Status = OrderStatus.Failed;
            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync(cancellationToken);

            await _audit.RecordAsync(new AuditActivityRecord(
                AuditCategory.Purchase,
                "order.payment_failed",
                ActorUserId: userId,
                TargetType: "Order",
                TargetId: order.OrderNumber,
                TargetTitle: string.Join(", ", order.Items.Select(x => x.TitleSnapshot)),
                Summary: $"Payment failed for order {order.OrderNumber}: {chargeResult.ErrorMessage ?? "declined"}.",
                AmountCents: order.TotalCents,
                Currency: order.Currency,
                IsSuccess: false), cancellationToken);

            return Result.Failure<OrderResponse>(Error.Validation(
                chargeResult.ErrorCode ?? "payment.failed",
                chargeResult.ErrorMessage ?? "Payment could not be completed."));
        }

        order.Status = OrderStatus.Paid;
        order.PaymentReference = chargeResult.PaymentReference;
        order.PaidAtUtc = now;
        dbContext.Orders.Add(order);

        var allGrantModIds = pendingItems.SelectMany(x => x.GrantModIds).Distinct().ToArray();
        var existingLibraryRows = await dbContext.UserLibraries
            .Where(l => l.UserId == userId && allGrantModIds.Contains(l.ModId))
            .ToDictionaryAsync(l => l.ModId, cancellationToken);

        foreach (var grantModId in allGrantModIds)
        {
            if (existingLibraryRows.TryGetValue(grantModId, out var existingRow))
            {
                existingRow.OrderId = order.Id;
                existingRow.IsRevoked = false;
                existingRow.RevokedAtUtc = null;
                existingRow.PurchasedAtUtc = now;
                existingRow.Touch(now);
            }
            else
            {
                dbContext.UserLibraries.Add(new UserLibrary
                {
                    UserId = userId,
                    ModId = grantModId,
                    OrderId = order.Id,
                    PurchasedAtUtc = now,
                    IsRevoked = false
                });
            }
        }

        if (grantedPlanIds.Count > 0)
        {
            var activeSubs = await dbContext.Subscriptions
                .Where(s => s.UserId == userId && s.IsActive)
                .ToListAsync(cancellationToken);
            foreach (var sub in activeSubs)
            {
                sub.IsActive = false;
                sub.EndsAtUtc = now;
                sub.Touch(now);
            }

            foreach (var planId in grantedPlanIds.Distinct())
            {
                dbContext.Subscriptions.Add(new UserSubscription
                {
                    UserId = userId,
                    PlanId = planId,
                    StartsAtUtc = now,
                    EndsAtUtc = now.AddMonths(1),
                    IsActive = true
                });
            }
        }

        var creditsByCreator = order.Items
            .Where(i => i.CreatorUserId != Guid.Empty && i.CreatorShareCents > 0)
            .GroupBy(i => i.CreatorUserId)
            .Select(g => new { CreatorId = g.Key, ShareCents = g.Sum(x => x.CreatorShareCents) })
            .ToList();

        foreach (var credit in creditsByCreator.Where(c => c.ShareCents > 0))
        {
            var wallet = await GetOrCreateCreatorWalletAsync(credit.CreatorId, cancellationToken);
            wallet.AvailableBalanceCents += credit.ShareCents;
            wallet.TotalEarnedCents += credit.ShareCents;
            wallet.RowVersion++;
            wallet.Touch(now);

            dbContext.WalletTransactions.Add(new WalletTransaction
            {
                CreatorUserId = credit.CreatorId,
                Type = WalletTransactionType.SaleCredit,
                AmountCents = credit.ShareCents,
                BalanceAfterCents = wallet.AvailableBalanceCents,
                OrderId = order.Id,
                PayoutStatus = PayoutStatus.None,
                Description = $"Sale credit for order {order.OrderNumber}"
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await outboxWriter.EnqueueAsync(
            new OrderPaidIntegrationEvent(Guid.NewGuid(), now, order.Id, order.OrderNumber, userId, order.TotalCents, order.Currency),
            cancellationToken);

        var boughtTitles = string.Join(", ", order.Items.Select(i => i.TitleSnapshot));
        var itemsJson = System.Text.Json.JsonSerializer.Serialize(order.Items.Select(i => new { i.ItemType, i.ReferenceId, i.TitleSnapshot, i.NetPriceCents }));
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Purchase,
            "order.completed",
            ActorUserId: userId,
            TargetType: "Order",
            TargetId: order.OrderNumber,
            TargetTitle: boughtTitles,
            Summary: $"Purchased [{boughtTitles}] (Total={order.TotalCents} {order.Currency}, Promo={order.PromoCodeSnapshot ?? "none"}).",
            NewValuesJson: itemsJson,
            AmountCents: order.TotalCents,
            Currency: order.Currency), cancellationToken);

        return Result.Success(MapOrder(order));
    }

    public async Task<Result<PagedResponse<OrderResponse>>> ListMyOrdersAsync(
        Guid userId,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Orders.AsNoTracking().Include(o => o.Items).Where(o => o.UserId == userId);
        var total = await query.LongCountAsync(cancellationToken);
        var orders = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<OrderResponse>(orders.Select(MapOrder).ToList(), paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<OrderReceiptFileResult>> BuildReceiptAsync(
        Guid orderId,
        Guid requesterUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var order = await dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
        {
            return Result.Failure<OrderReceiptFileResult>(Error.NotFound("monetization.order_not_found", "Order not found."));
        }

        if (order.UserId != requesterUserId && !isAdmin)
        {
            return Result.Failure<OrderReceiptFileResult>(Error.Forbidden("orders.forbidden", "You do not have permission to access this order receipt."));
        }

        var receiptText = OrderReceiptFormatter.FormatText(MapOrder(order));
        var fileName = $"{order.OrderNumber}-receipt.txt";
        return Result.Success(new OrderReceiptFileResult(fileName, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(receiptText)));
    }

    public async Task<Result<IReadOnlyList<UserLibraryItemResponse>>> ListMyLibraryAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var entries = await dbContext.UserLibraries.AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.PurchasedAtUtc)
            .ToListAsync(cancellationToken);

        var modIds = entries.Select(e => e.ModId).Distinct().ToArray();
        var mods = await modLookup.GetByIdsAsync(modIds, cancellationToken);

        var result = entries.Select(e =>
        {
            mods.TryGetValue(e.ModId, out var mod);
            return new UserLibraryItemResponse(
                e.Id, e.ModId, mod?.GameSlug, mod?.Slug, mod?.Title, mod?.ThumbnailUrl,
                e.OrderId, e.PurchasedAtUtc, e.IsRevoked, e.RevokedAtUtc);
        }).ToList();

        return Result.Success<IReadOnlyList<UserLibraryItemResponse>>(result);
    }

    public async Task<Result<IReadOnlyList<ModPackResponse>>> ListModPacksAsync(
        string? gameSlug,
        bool includeUnpublished,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.ModPacks.AsNoTracking().Include(p => p.Items).AsQueryable();
        if (!includeUnpublished)
        {
            query = query.Where(p => p.IsPublished);
        }

        if (!string.IsNullOrWhiteSpace(gameSlug))
        {
            var normalized = gameSlug.Trim().ToLowerInvariant();
            query = query.Where(p => p.GameSlug == normalized);
        }

        var packs = await query.OrderByDescending(p => p.CreatedAtUtc).ToListAsync(cancellationToken);
        var allModIds = packs.SelectMany(p => p.Items.Select(i => i.ModId)).Distinct().ToArray();
        var modMap = await modLookup.GetByIdsAsync(allModIds, cancellationToken);

        return Result.Success<IReadOnlyList<ModPackResponse>>(packs.Select(p => MapPack(p, modMap)).ToList());
    }

    public async Task<Result<ModPackResponse>> GetModPackAsync(Guid packId, CancellationToken cancellationToken = default)
    {
        var pack = await dbContext.ModPacks.AsNoTracking().Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == packId, cancellationToken);
        if (pack is null)
        {
            return Result.Failure<ModPackResponse>(Error.NotFound("monetization.pack_not_found", "ModPack not found."));
        }

        var modMap = await modLookup.GetByIdsAsync(pack.Items.Select(i => i.ModId).ToArray(), cancellationToken);
        return Result.Success(MapPack(pack, modMap));
    }

    public async Task<Result<ModPackResponse>> CreateModPackAsync(
        Guid creatorUserId,
        bool isAdmin,
        SaveModPackRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.GameSlug) || request.ModIds is null || request.ModIds.Count == 0)
        {
            return Result.Failure<ModPackResponse>(Error.Validation("validation.failed", "Title, gameSlug and at least one mod are required."));
        }

        var modIds = request.ModIds.Distinct().ToArray();
        var modMap = await modLookup.GetByIdsAsync(modIds, cancellationToken);
        if (modMap.Count != modIds.Length)
        {
            return Result.Failure<ModPackResponse>(Error.NotFound("mod.not_found", "One or more mods in pack were not found."));
        }

        if (!isAdmin && modMap.Values.Any(m => m.PrimaryAuthorId != creatorUserId))
        {
            return Result.Failure<ModPackResponse>(Error.Forbidden("mod.forbidden", "You can only bundle your own mods."));
        }

        var baseSlug = SlugGenerator.Generate(request.Title);
        var slug = baseSlug;
        var suffix = 2;
        while (await dbContext.ModPacks.AnyAsync(p => p.Slug == slug, cancellationToken))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        var discount = Math.Clamp(request.DiscountPercent, 0, 90);
        var computedPrice = request.PriceCents > 0
            ? request.PriceCents
            : Math.Max(0, (modMap.Values.Sum(m => m.PriceCents) * (100 - discount)) / 100);

        var pack = new ModPack
        {
            CreatorUserId = creatorUserId,
            Slug = slug,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            ThumbnailUrl = request.ThumbnailUrl?.Trim(),
            GameSlug = request.GameSlug.Trim().ToLowerInvariant(),
            DiscountPercent = discount,
            PriceCents = computedPrice,
            IsPublished = request.IsPublished
        };

        foreach (var modId in modIds)
        {
            pack.Items.Add(new ModPackItem { ModId = modId });
        }

        dbContext.ModPacks.Add(pack);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(MapPack(pack, modMap));
    }

    public async Task<Result<ModPackResponse>> UpdateModPackAsync(
        Guid packId,
        Guid userId,
        bool isAdmin,
        SaveModPackRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pack = await dbContext.ModPacks.Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == packId, cancellationToken);
        if (pack is null)
        {
            return Result.Failure<ModPackResponse>(Error.NotFound("monetization.pack_not_found", "ModPack not found."));
        }

        if (!isAdmin && pack.CreatorUserId != userId)
        {
            return Result.Failure<ModPackResponse>(Error.Forbidden("mod.forbidden", "Only the pack owner or admin can update this pack."));
        }

        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.GameSlug))
        {
            return Result.Failure<ModPackResponse>(Error.Validation("validation.failed", "Title and gameSlug are required."));
        }

        var modIds = (request.ModIds ?? []).Distinct().ToArray();
        var modMap = await modLookup.GetByIdsAsync(modIds, cancellationToken);
        if (modIds.Length == 0 || modMap.Count != modIds.Length)
        {
            return Result.Failure<ModPackResponse>(Error.Validation("validation.failed", "Valid mod IDs are required."));
        }

        var discount = Math.Clamp(request.DiscountPercent, 0, 90);
        pack.Title = request.Title.Trim();
        pack.Description = request.Description?.Trim() ?? string.Empty;
        pack.ThumbnailUrl = request.ThumbnailUrl?.Trim();
        pack.GameSlug = request.GameSlug.Trim().ToLowerInvariant();
        pack.DiscountPercent = discount;
        pack.PriceCents = request.PriceCents > 0
            ? request.PriceCents
            : Math.Max(0, (modMap.Values.Sum(m => m.PriceCents) * (100 - discount)) / 100);
        pack.IsPublished = request.IsPublished;
        pack.Touch(clock.UtcNow);

        dbContext.ModPackItems.RemoveRange(pack.Items);
        foreach (var modId in modIds)
        {
            pack.Items.Add(new ModPackItem { ModPackId = pack.Id, ModId = modId });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(MapPack(pack, modMap));
    }

    public async Task<Result> DeleteModPackAsync(Guid packId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var pack = await dbContext.ModPacks.FirstOrDefaultAsync(p => p.Id == packId, cancellationToken);
        if (pack is null)
        {
            return Result.Failure(Error.NotFound("monetization.pack_not_found", "ModPack not found."));
        }

        if (!isAdmin && pack.CreatorUserId != userId)
        {
            return Result.Failure(Error.Forbidden("mod.forbidden", "Only the pack owner or admin can delete this pack."));
        }

        dbContext.ModPacks.Remove(pack);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<PagedResponse<OrderResponse>>> AdminListOrdersAsync(
        OrderStatus? status,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Orders.AsNoTracking().Include(o => o.Items).AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var orders = await query
            .OrderByDescending(o => o.CreatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<OrderResponse>(orders.Select(MapOrder).ToList(), paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<OrderResponse>> AdminRefundOrderAsync(
        Guid adminUserId,
        Guid orderId,
        RefundOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        _ = adminUserId;
        var reason = string.IsNullOrWhiteSpace(request?.Reason) ? "Refund processed by administrator." : request.Reason.Trim();

        var order = await dbContext.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
        {
            return Result.Failure<OrderResponse>(Error.NotFound("monetization.order_not_found", "Order not found."));
        }

        if (order.Status != OrderStatus.Paid)
        {
            return Result.Failure<OrderResponse>(Error.Conflict("monetization.order_not_refundable", $"Order in status '{order.Status}' cannot be refunded."));
        }

        var refundResult = await paymentGateway.RefundAsync(order.PaymentReference ?? string.Empty, order.TotalCents, order.Currency, cancellationToken);
        if (!refundResult.IsSuccess)
        {
            return Result.Failure<OrderResponse>(Error.Validation("payment.refund_failed", refundResult.ErrorMessage ?? "Refund gateway rejected request."));
        }

        var now = clock.UtcNow;
        order.Status = OrderStatus.Refunded;
        order.RefundedAtUtc = now;
        order.RefundReason = reason;
        order.Touch(now);

        var licenses = await dbContext.UserLibraries
            .Where(l => l.OrderId == order.Id && !l.IsRevoked)
            .ToListAsync(cancellationToken);
        foreach (var license in licenses)
        {
            license.IsRevoked = true;
            license.RevokedAtUtc = now;
            license.Touch(now);
        }

        var refundedPlanIds = order.Items
            .Where(i => i.ItemType == OrderItemType.SubscriptionPlan)
            .Select(i => i.ReferenceId)
            .Distinct()
            .ToArray();
        if (refundedPlanIds.Length > 0)
        {
            var activeSubs = await dbContext.Subscriptions
                .Where(s => s.UserId == order.UserId && s.IsActive && refundedPlanIds.Contains(s.PlanId))
                .ToListAsync(cancellationToken);
            foreach (var sub in activeSubs)
            {
                sub.IsActive = false;
                sub.EndsAtUtc = now;
                sub.Touch(now);
            }
        }

        var clawbacksByCreator = order.Items
            .Where(i => i.CreatorUserId != Guid.Empty && i.CreatorShareCents > 0)
            .GroupBy(i => i.CreatorUserId)
            .Select(g => new { CreatorId = g.Key, ClawbackCents = g.Sum(x => x.CreatorShareCents) })
            .ToList();

        foreach (var clawback in clawbacksByCreator.Where(c => c.ClawbackCents > 0))
        {
            var wallet = await GetOrCreateCreatorWalletAsync(clawback.CreatorId, cancellationToken);
            wallet.AvailableBalanceCents -= clawback.ClawbackCents;
            wallet.RowVersion++;
            wallet.Touch(now);

            dbContext.WalletTransactions.Add(new WalletTransaction
            {
                CreatorUserId = clawback.CreatorId,
                Type = WalletTransactionType.RefundClawback,
                AmountCents = -clawback.ClawbackCents,
                BalanceAfterCents = wallet.AvailableBalanceCents,
                OrderId = order.Id,
                PayoutStatus = PayoutStatus.None,
                Description = $"Refund clawback for order {order.OrderNumber}: {reason}"
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var buyer = await userDirectory.GetSummaryAsync(order.UserId, cancellationToken);
        if (buyer is not null)
        {
            var subject = buyer.PreferredLanguage == SupportedLanguages.Turkish
                ? $"Sipariş İadesi Tamamlandı ({order.OrderNumber})"
                : $"Order Refunded ({order.OrderNumber})";
            var body = buyer.PreferredLanguage == SupportedLanguages.Turkish
                ? $"{order.OrderNumber} numaralı siparişiniz iade edildi. Neden: {reason}"
                : $"Your order {order.OrderNumber} has been refunded. Reason: {reason}";
            await emailSender.SendAsync($"{buyer.UserName}@users.modforge.local", subject, body, buyer.PreferredLanguage, cancellationToken);
        }

        await outboxWriter.EnqueueAsync(
            new OrderRefundedIntegrationEvent(Guid.NewGuid(), now, order.Id, order.OrderNumber, order.UserId, order.TotalCents, order.Currency, reason),
            cancellationToken);

        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Purchase,
            "order.refunded",
            ActorUserId: adminUserId,
            TargetType: "Order",
            TargetId: order.OrderNumber,
            TargetTitle: string.Join(", ", order.Items.Select(i => i.TitleSnapshot)),
            Summary: $"Refunded order {order.OrderNumber} for buyer {order.UserId}. Reason: {reason}",
            AmountCents: order.TotalCents,
            Currency: order.Currency), cancellationToken);

        return Result.Success(MapOrder(order));
    }

    private async Task<CreatorWallet> GetOrCreateCreatorWalletAsync(Guid creatorUserId, CancellationToken cancellationToken)
    {
        var wallet = await dbContext.CreatorWallets.FirstOrDefaultAsync(w => w.CreatorUserId == creatorUserId, cancellationToken);
        if (wallet is not null)
        {
            return wallet;
        }

        wallet = new CreatorWallet { CreatorUserId = creatorUserId, RowVersion = 1 };
        dbContext.CreatorWallets.Add(wallet);
        return wallet;
    }

    private static string? NormalizeIdempotencyKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        return trimmed.Length > 128 ? trimmed[..128] : trimmed;
    }

    private static OrderResponse MapOrder(Order order) =>
        new(
            order.Id, order.UserId, order.OrderNumber, order.Status, order.Currency,
            order.SubtotalCents, order.DiscountCents, order.TotalCents, order.PlatformFeeCents,
            order.CreatorShareTotalCents, order.PromoCodeSnapshot, order.PaymentProvider,
            order.PaymentReference, order.CardBrand, order.CardLast4, order.PaidAtUtc,
            order.RefundedAtUtc, order.RefundReason, order.CreatedAtUtc,
            order.Items.Select(i => new OrderItemResponse(
                i.Id, i.ItemType, i.ReferenceId, i.TitleSnapshot, i.CreatorUserId,
                i.UnitPriceCents, i.NetPriceCents, i.CreatorShareCents, i.PlatformFeeCents)).ToList());

    private static ModPackResponse MapPack(ModPack pack, IReadOnlyDictionary<Guid, ModLookupDto> modMap) =>
        new(
            pack.Id, pack.CreatorUserId, pack.Slug, pack.Title, pack.Description, pack.ThumbnailUrl,
            pack.GameSlug, pack.DiscountPercent, pack.PriceCents, pack.IsPublished,
            pack.Items.Select(i =>
            {
                modMap.TryGetValue(i.ModId, out var m);
                return new ModPackItemDetailDto(i.ModId, m?.Slug ?? string.Empty, m?.GameSlug ?? pack.GameSlug, m?.Title ?? "Unknown", m?.ThumbnailUrl, m?.PriceCents ?? 0);
            }).ToList(),
            pack.CreatedAtUtc, pack.UpdatedAtUtc);
}

public sealed class CreatorWalletService(
    MonetizationDbContext dbContext,
    IOptions<MonetizationOptions> options,
    IClock clock,
    IActivityAuditService? activityAudit = null) : ICreatorWalletService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    public async Task<Result<CreatorWalletSummaryResponse>> GetWalletSummaryAsync(Guid creatorUserId, CancellationToken cancellationToken = default)
    {
        var wallet = await dbContext.CreatorWallets.AsNoTracking()
            .FirstOrDefaultAsync(w => w.CreatorUserId == creatorUserId, cancellationToken);
        var transactions = await dbContext.WalletTransactions.AsNoTracking()
            .Where(t => t.CreatorUserId == creatorUserId)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Take(50)
            .Select(t => MapTx(t))
            .ToListAsync(cancellationToken);

        return Result.Success(new CreatorWalletSummaryResponse(
            wallet?.AvailableBalanceCents ?? 0,
            wallet?.PendingPayoutCents ?? 0,
            wallet?.TotalEarnedCents ?? 0,
            wallet?.TotalPaidOutCents ?? 0,
            options.Value.MinPayoutCents,
            options.Value.Currency,
            transactions));
    }

    public async Task<Result<WalletTransactionResponse>> RequestPayoutAsync(
        Guid creatorUserId,
        RequestPayoutRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AmountCents < options.Value.MinPayoutCents)
        {
            return Result.Failure<WalletTransactionResponse>(Error.Validation(
                "wallet.below_min_payout",
                $"Minimum payout amount is {options.Value.MinPayoutCents} cents."));
        }

        if (string.IsNullOrWhiteSpace(request.Destination))
        {
            return Result.Failure<WalletTransactionResponse>(Error.Validation("wallet.destination_required", "Payout destination is required."));
        }

        var wallet = await dbContext.CreatorWallets.FirstOrDefaultAsync(w => w.CreatorUserId == creatorUserId, cancellationToken);
        if (wallet is null || wallet.AvailableBalanceCents < request.AmountCents)
        {
            return Result.Failure<WalletTransactionResponse>(Error.Validation("wallet.insufficient_balance", "Insufficient available balance."));
        }

        var now = clock.UtcNow;
        wallet.AvailableBalanceCents -= request.AmountCents;
        wallet.PendingPayoutCents += request.AmountCents;
        wallet.RowVersion++;
        wallet.Touch(now);

        var tx = new WalletTransaction
        {
            CreatorUserId = creatorUserId,
            Type = WalletTransactionType.PayoutRequest,
            AmountCents = -request.AmountCents,
            BalanceAfterCents = wallet.AvailableBalanceCents,
            PayoutStatus = PayoutStatus.Pending,
            PayoutDestination = request.Destination.Trim(),
            Description = $"Payout request to {request.Destination.Trim()}"
        };

        dbContext.WalletTransactions.Add(tx);
        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Purchase,
            "payout.requested",
            ActorUserId: creatorUserId,
            TargetType: "WalletTransaction",
            TargetId: tx.Id.ToString(),
            TargetTitle: request.Destination.Trim(),
            Summary: $"Creator requested payout of {request.AmountCents} {options.Value.Currency} to {request.Destination.Trim()}.",
            AmountCents: request.AmountCents,
            Currency: options.Value.Currency), cancellationToken);
        return Result.Success(MapTx(tx));
    }

    public async Task<Result<CreatorAnalyticsResponse>> GetAnalyticsAsync(
        Guid creatorUserId,
        int days,
        CancellationToken cancellationToken = default)
    {
        var clampedDays = Math.Clamp(days, 1, 365);
        var since = clock.UtcNow.AddDays(-clampedDays);

        var rows = await (
            from oi in dbContext.OrderItems.AsNoTracking()
            join o in dbContext.Orders.AsNoTracking() on oi.OrderId equals o.Id
            where oi.CreatorUserId == creatorUserId
                && o.Status == OrderStatus.Paid
                && o.PaidAtUtc != null
                && o.PaidAtUtc >= since
            select new
            {
                o.PaidAtUtc,
                oi.ReferenceId,
                oi.TitleSnapshot,
                oi.NetPriceCents,
                oi.CreatorShareCents
            }
        ).ToListAsync(cancellationToken);

        var daily = rows
            .GroupBy(r => DateOnly.FromDateTime(r.PaidAtUtc!.Value.UtcDateTime))
            .OrderBy(g => g.Key)
            .Select(g => new DailyRevenuePoint(g.Key, g.Sum(x => x.NetPriceCents), g.Sum(x => x.CreatorShareCents), g.Count()))
            .ToList();

        var topMods = rows
            .GroupBy(r => new { r.ReferenceId, r.TitleSnapshot })
            .OrderByDescending(g => g.Sum(x => x.CreatorShareCents))
            .Take(10)
            .Select(g => new TopModRevenueDto(g.Key.ReferenceId, g.Key.TitleSnapshot, g.Sum(x => x.CreatorShareCents), g.Count()))
            .ToList();

        return Result.Success(new CreatorAnalyticsResponse(
            clampedDays,
            rows.Sum(r => r.NetPriceCents),
            rows.Sum(r => r.CreatorShareCents),
            rows.Count,
            daily,
            topMods));
    }

    public async Task<Result<PagedResponse<WalletTransactionResponse>>> AdminListPayoutsAsync(
        PayoutStatus? status,
        PagedRequest paging,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.WalletTransactions.AsNoTracking()
            .Where(t => t.Type == WalletTransactionType.PayoutRequest);
        if (status.HasValue)
        {
            query = query.Where(t => t.PayoutStatus == status.Value);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .Select(t => MapTx(t))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResponse<WalletTransactionResponse>(items, paging.NormalizedPage, paging.NormalizedPageSize, total));
    }

    public async Task<Result<WalletTransactionResponse>> AdminResolvePayoutAsync(
        Guid adminUserId,
        Guid transactionId,
        ResolvePayoutRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tx = await dbContext.WalletTransactions.FirstOrDefaultAsync(
            t => t.Id == transactionId && t.Type == WalletTransactionType.PayoutRequest,
            cancellationToken);
        if (tx is null)
        {
            return Result.Failure<WalletTransactionResponse>(Error.NotFound("wallet.payout_not_found", "Payout request not found."));
        }

        if (tx.PayoutStatus != PayoutStatus.Pending)
        {
            return Result.Failure<WalletTransactionResponse>(Error.Conflict("wallet.payout_already_resolved", "Payout request has already been resolved."));
        }

        var wallet = await dbContext.CreatorWallets.FirstOrDefaultAsync(w => w.CreatorUserId == tx.CreatorUserId, cancellationToken);
        if (wallet is null)
        {
            return Result.Failure<WalletTransactionResponse>(Error.NotFound("wallet.not_found", "Creator wallet not found."));
        }

        var payoutAmount = Math.Abs(tx.AmountCents);
        var now = clock.UtcNow;
        tx.ResolvedAtUtc = now;
        tx.ResolvedByUserId = adminUserId;
        tx.ResolutionNote = request.Note?.Trim();
        tx.Touch(now);

        wallet.PendingPayoutCents = Math.Max(0, wallet.PendingPayoutCents - payoutAmount);
        wallet.RowVersion++;
        wallet.Touch(now);

        if (request.Approve)
        {
            tx.PayoutStatus = PayoutStatus.Paid;
            wallet.TotalPaidOutCents += payoutAmount;
        }
        else
        {
            tx.PayoutStatus = PayoutStatus.Rejected;
            wallet.AvailableBalanceCents += payoutAmount;
            dbContext.WalletTransactions.Add(new WalletTransaction
            {
                CreatorUserId = tx.CreatorUserId,
                Type = WalletTransactionType.PayoutRejectedRefund,
                AmountCents = payoutAmount,
                BalanceAfterCents = wallet.AvailableBalanceCents,
                PayoutStatus = PayoutStatus.None,
                Description = $"Payout rejected refund: {tx.ResolutionNote ?? "Rejected by admin"}"
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Purchase,
            request.Approve ? "payout.approved" : "payout.rejected",
            ActorUserId: adminUserId,
            TargetType: "WalletTransaction",
            TargetId: tx.Id.ToString(),
            TargetTitle: tx.PayoutDestination,
            Summary: $"Admin {(request.Approve ? "approved" : "rejected")} payout {payoutAmount} {options.Value.Currency} for creator {tx.CreatorUserId}.",
            AmountCents: payoutAmount,
            Currency: options.Value.Currency), cancellationToken);
        return Result.Success(MapTx(tx));
    }

    public async Task<Result<IReadOnlyList<PromoCodeResponse>>> AdminListPromosAsync(CancellationToken cancellationToken = default)
    {
        var promos = await dbContext.PromoCodes.AsNoTracking()
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => MapPromo(p))
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PromoCodeResponse>>(promos);
    }

    public async Task<Result<PromoCodeResponse>> AdminCreatePromoAsync(SavePromoCodeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var code = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || request.DiscountPercent is < 1 or > 90)
        {
            return Result.Failure<PromoCodeResponse>(Error.Validation("validation.failed", "Valid code and discount (1-90%) are required."));
        }

        if (await dbContext.PromoCodes.AnyAsync(p => p.Code == code, cancellationToken))
        {
            return Result.Failure<PromoCodeResponse>(Error.Conflict("promo.exists", $"Promo code '{code}' already exists."));
        }

        var promo = new PromoCode
        {
            Code = code,
            DiscountPercent = request.DiscountPercent,
            MaxUses = request.MaxUses,
            ExpiresAtUtc = request.ExpiresAtUtc,
            IsActive = request.IsActive
        };

        dbContext.PromoCodes.Add(promo);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(MapPromo(promo));
    }

    public async Task<Result<PromoCodeResponse>> AdminUpdatePromoAsync(Guid promoId, SavePromoCodeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var promo = await dbContext.PromoCodes.FirstOrDefaultAsync(p => p.Id == promoId, cancellationToken);
        if (promo is null)
        {
            return Result.Failure<PromoCodeResponse>(Error.NotFound("promo.not_found", "Promo code not found."));
        }

        if (request.DiscountPercent is < 1 or > 90)
        {
            return Result.Failure<PromoCodeResponse>(Error.Validation("validation.failed", "Discount must be between 1 and 90."));
        }

        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            promo.Code = request.Code.Trim().ToUpperInvariant();
        }

        promo.DiscountPercent = request.DiscountPercent;
        promo.MaxUses = request.MaxUses;
        promo.ExpiresAtUtc = request.ExpiresAtUtc;
        promo.IsActive = request.IsActive;
        promo.Touch(clock.UtcNow);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(MapPromo(promo));
    }

    public async Task<Result> AdminDeletePromoAsync(Guid promoId, CancellationToken cancellationToken = default)
    {
        var promo = await dbContext.PromoCodes.FirstOrDefaultAsync(p => p.Id == promoId, cancellationToken);
        if (promo is null)
        {
            return Result.Failure(Error.NotFound("promo.not_found", "Promo code not found."));
        }

        dbContext.PromoCodes.Remove(promo);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static WalletTransactionResponse MapTx(WalletTransaction t) =>
        new(t.Id, t.CreatorUserId, t.Type, t.AmountCents, t.BalanceAfterCents, t.OrderId, t.PayoutStatus,
            t.PayoutDestination, t.Description, t.ResolvedAtUtc, t.ResolutionNote, t.CreatedAtUtc);

    private static PromoCodeResponse MapPromo(PromoCode p) =>
        new(p.Id, p.Code, p.DiscountPercent, p.MaxUses, p.UsedCount, p.ExpiresAtUtc, p.IsActive, p.CreatedAtUtc);
}
