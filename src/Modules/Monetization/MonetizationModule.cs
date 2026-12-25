using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Monetization.Application;
using ModForge.Modules.Monetization.Domain;
using ModForge.Modules.Monetization.Endpoints;
using ModForge.Modules.Monetization.Infrastructure;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Monetization;

public sealed class SubscriptionPlan : Entity
{
    public string Code { get; set; } = string.Empty;
    public string NameTr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public int MaxSpeedKbps { get; set; }
    public int MaxConcurrentDownloads { get; set; }
    public bool CanBulkDownloadCollections { get; set; }
    public bool IsAdFree { get; set; }
    public int MonthlyPriceCents { get; set; }
}

public sealed class UserSubscription : Entity
{
    public Guid UserId { get; set; }
    public Guid PlanId { get; set; }
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset? EndsAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AuthorDonationLink : Entity
{
    public Guid AuthorUserId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

public sealed class DonationPointWallet : Entity
{
    public Guid UserId { get; set; }
    public long BalancePoints { get; set; }
}

public sealed class DonationPointLedgerEntry : Entity
{
    public Guid UserId { get; set; }
    public long DeltaPoints { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? ReferenceModId { get; set; }
}

public sealed class MonetizationDbContext(DbContextOptions<MonetizationDbContext> options) : DbContext(options)
{
    public DbSet<SubscriptionPlan> Plans => Set<SubscriptionPlan>();
    public DbSet<UserSubscription> Subscriptions => Set<UserSubscription>();
    public DbSet<AuthorDonationLink> DonationLinks => Set<AuthorDonationLink>();
    public DbSet<DonationPointWallet> Wallets => Set<DonationPointWallet>();
    public DbSet<DonationPointLedgerEntry> Ledger => Set<DonationPointLedgerEntry>();
    public DbSet<ModPack> ModPacks => Set<ModPack>();
    public DbSet<ModPackItem> ModPackItems => Set<ModPackItem>();
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<UserLibrary> UserLibraries => Set<UserLibrary>();
    public DbSet<CreatorWallet> CreatorWallets => Set<CreatorWallet>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Monetization);

        modelBuilder.Entity<SubscriptionPlan>(e =>
        {
            e.ToTable("subscription_plans");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<UserSubscription>(e =>
        {
            e.ToTable("user_subscriptions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.IsActive });
        });

        modelBuilder.Entity<AuthorDonationLink>().ToTable("author_donation_links").HasKey(x => x.Id);
        modelBuilder.Entity<DonationPointWallet>(e =>
        {
            e.ToTable("donation_point_wallets");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId).IsUnique();
        });

        modelBuilder.Entity<DonationPointLedgerEntry>().ToTable("donation_point_ledger").HasKey(x => x.Id);

        modelBuilder.Entity<ModPack>(e =>
        {
            e.ToTable("mod_packs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(160).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.GameSlug).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.CreatorUserId);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.ModPackId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ModPackItem>(e =>
        {
            e.ToTable("mod_pack_items");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ModPackId, x.ModId }).IsUnique();
        });

        modelBuilder.Entity<PromoCode>(e =>
        {
            e.ToTable("promo_codes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.OrderNumber).HasMaxLength(64).IsRequired();
            e.Property(x => x.IdempotencyKey).HasMaxLength(128);
            e.Property(x => x.Currency).HasMaxLength(10).IsRequired();
            e.Property(x => x.PaymentProvider).HasMaxLength(40).IsRequired();
            e.Property(x => x.CardBrand).HasMaxLength(32);
            e.Property(x => x.CardLast4).HasMaxLength(4);
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.Status, x.CreatedAtUtc });
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.ToTable("order_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.TitleSnapshot).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.CreatorUserId);
            e.HasIndex(x => x.OrderId);
        });

        modelBuilder.Entity<UserLibrary>(e =>
        {
            e.ToTable("user_library");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.ModId }).IsUnique();
            e.HasIndex(x => x.OrderId);
        });

        modelBuilder.Entity<CreatorWallet>(e =>
        {
            e.ToTable("creator_wallets");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CreatorUserId).IsUnique();
            e.Property(x => x.RowVersion).IsConcurrencyToken();
        });

        modelBuilder.Entity<WalletTransaction>(e =>
        {
            e.ToTable("wallet_transactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.HasIndex(x => new { x.CreatorUserId, x.CreatedAtUtc });
            e.HasIndex(x => new { x.Type, x.PayoutStatus });
        });
    }
}

public sealed record QuotaPolicyDto(string PlanCode, int MaxSpeedKbps, int MaxConcurrentDownloads, bool CanBulkDownloadCollections, bool IsAdFree);
public sealed record AddDonationLinkRequest(string Provider, string Url);
public sealed record AwardDonationPointsRequest(Guid RecipientUserId, long Points, string Reason, Guid? ReferenceModId);
public sealed record WalletSummaryResponse(long BalancePoints, IReadOnlyList<DonationPointLedgerEntry> RecentEntries);

public interface IQuotaPolicyService
{
    Task<QuotaPolicyDto> GetEffectiveQuotaAsync(Guid? userId, CancellationToken cancellationToken = default);
}

public interface IMonetizationService
{
    Task<Result<IReadOnlyList<SubscriptionPlan>>> ListPlansAsync(CancellationToken cancellationToken = default);
    Task<Result<QuotaPolicyDto>> GetQuotaAsync(Guid? userId, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<AuthorDonationLink>>> ListDonationLinksAsync(Guid authorUserId, CancellationToken cancellationToken = default);
    Task<Result<AuthorDonationLink>> AddDonationLinkAsync(Guid authorUserId, AddDonationLinkRequest request, CancellationToken cancellationToken = default);
    Task<Result<WalletSummaryResponse>> GetWalletAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Result<WalletSummaryResponse>> AwardPointsAsync(AwardDonationPointsRequest request, CancellationToken cancellationToken = default);
    Task<Result<WalletSummaryResponse>> TipAuthorAsync(Guid senderUserId, Guid modId, long points, CancellationToken cancellationToken = default);
}

public sealed class MonetizationService(
    MonetizationDbContext dbContext,
    IModLookupService modLookup,
    IClock clock,
    IActivityAuditService? activityAudit = null) : IMonetizationService, IQuotaPolicyService
{
    private readonly IActivityAuditService _audit = activityAudit ?? NoOpActivityAuditService.Instance;
    private static readonly QuotaPolicyDto FreeFallback = new("free", 3072, 2, false, false);

    public async Task<Result<IReadOnlyList<SubscriptionPlan>>> ListPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await dbContext.Plans.AsNoTracking().OrderBy(p => p.MonthlyPriceCents).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<SubscriptionPlan>>(plans);
    }

    public async Task<QuotaPolicyDto> GetEffectiveQuotaAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        if (userId is null) return FreeFallback;

        var activeSub = await dbContext.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId.Value && s.IsActive && (s.EndsAtUtc == null || s.EndsAtUtc > clock.UtcNow))
            .OrderByDescending(s => s.StartsAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeSub is null) return FreeFallback;

        var plan = await dbContext.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == activeSub.PlanId, cancellationToken);
        return plan is null
            ? FreeFallback
            : new QuotaPolicyDto(plan.Code, plan.MaxSpeedKbps, plan.MaxConcurrentDownloads, plan.CanBulkDownloadCollections, plan.IsAdFree);
    }

    public async Task<Result<QuotaPolicyDto>> GetQuotaAsync(Guid? userId, CancellationToken cancellationToken = default) =>
        Result.Success(await GetEffectiveQuotaAsync(userId, cancellationToken));

    public async Task<Result<IReadOnlyList<AuthorDonationLink>>> ListDonationLinksAsync(Guid authorUserId, CancellationToken cancellationToken = default)
    {
        var links = await dbContext.DonationLinks.AsNoTracking().Where(l => l.AuthorUserId == authorUserId).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<AuthorDonationLink>>(links);
    }

    public async Task<Result<AuthorDonationLink>> AddDonationLinkAsync(Guid authorUserId, AddDonationLinkRequest request, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
        {
            return Result.Failure<AuthorDonationLink>(Error.Validation("validation.failed", "Valid HTTP/HTTPS URL required."));
        }

        var link = new AuthorDonationLink { AuthorUserId = authorUserId, Provider = request.Provider.Trim(), Url = uri.ToString() };
        dbContext.DonationLinks.Add(link);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success(link);
    }

    public async Task<Result<WalletSummaryResponse>> GetWalletAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var wallet = await dbContext.Wallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);
        var entries = await dbContext.Ledger.AsNoTracking()
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.CreatedAtUtc)
            .Take(25)
            .ToListAsync(cancellationToken);

        return Result.Success(new WalletSummaryResponse(wallet?.BalancePoints ?? 0, entries));
    }

    public async Task<Result<WalletSummaryResponse>> AwardPointsAsync(AwardDonationPointsRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Points <= 0) return Result.Failure<WalletSummaryResponse>(Error.Validation("validation.failed", "Points must be positive."));

        var wallet = await GetOrCreateWalletAsync(request.RecipientUserId, cancellationToken);
        wallet.BalancePoints += request.Points;
        dbContext.Ledger.Add(new DonationPointLedgerEntry
        {
            UserId = request.RecipientUserId,
            DeltaPoints = request.Points,
            Reason = request.Reason.Trim(),
            ReferenceModId = request.ReferenceModId
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetWalletAsync(request.RecipientUserId, cancellationToken);
    }

    public async Task<Result<WalletSummaryResponse>> TipAuthorAsync(Guid senderUserId, Guid modId, long points, CancellationToken cancellationToken = default)
    {
        if (points <= 0) return Result.Failure<WalletSummaryResponse>(Error.Validation("validation.failed", "Points must be positive."));
        var mod = await modLookup.GetByIdAsync(modId, cancellationToken);
        if (mod is null) return Result.Failure<WalletSummaryResponse>(Error.NotFound("mod.not_found", "Mod not found."));

        var senderWallet = await GetOrCreateWalletAsync(senderUserId, cancellationToken);
        if (senderWallet.BalancePoints < points)
        {
            return Result.Failure<WalletSummaryResponse>(Error.Validation("points.insufficient", "Insufficient donation points."));
        }

        var authorWallet = await GetOrCreateWalletAsync(mod.PrimaryAuthorId, cancellationToken);
        senderWallet.BalancePoints -= points;
        authorWallet.BalancePoints += points;

        dbContext.Ledger.Add(new DonationPointLedgerEntry { UserId = senderUserId, DeltaPoints = -points, Reason = $"Tip for {mod.Title}", ReferenceModId = modId });
        dbContext.Ledger.Add(new DonationPointLedgerEntry { UserId = mod.PrimaryAuthorId, DeltaPoints = points, Reason = $"Tip received for {mod.Title}", ReferenceModId = modId });

        await dbContext.SaveChangesAsync(cancellationToken);
        await _audit.RecordAsync(new AuditActivityRecord(
            AuditCategory.Purchase,
            "donation.tipped",
            ActorUserId: senderUserId,
            TargetType: "Mod",
            TargetId: modId.ToString(),
            TargetTitle: mod.Title,
            Summary: $"Tipped {points} donation points for mod '{mod.Title}'.",
            AmountCents: points,
            Currency: "PTS"), cancellationToken);
        return await GetWalletAsync(senderUserId, cancellationToken);
    }

    private async Task<DonationPointWallet> GetOrCreateWalletAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await dbContext.Wallets.FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);
        if (wallet is not null) return wallet;

        wallet = new DonationPointWallet { UserId = userId, BalancePoints = 0 };
        dbContext.Wallets.Add(wallet);
        return wallet;
    }
}

public static class MonetizationModuleExtensions
{
    public static IServiceCollection AddMonetizationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        var paymentOptions = configuration.GetSection(PaymentOptions.SectionName).Get<PaymentOptions>() ?? new PaymentOptions();
        services.AddDbContext<MonetizationDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Monetization));

        services.AddSingleton<DemoPaymentGateway>();
        if (string.Equals(paymentOptions.Provider, PaymentOptions.IyzicoProvider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IPaymentGateway, IyzicoPaymentGateway>();
        }
        else
        {
            services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<DemoPaymentGateway>());
        }

        services.AddScoped<MonetizationService>();
        services.AddScoped<IMonetizationService>(sp => sp.GetRequiredService<MonetizationService>());
        services.AddScoped<IQuotaPolicyService>(sp => sp.GetRequiredService<MonetizationService>());
        services.AddScoped<ICommerceService, CommerceService>();
        services.AddScoped<ICreatorWalletService, CreatorWalletService>();
        services.AddScoped<IModEntitlementChecker, ModAccessEntitlementChecker>();
        services.AddScoped<IModOwnershipLookup, ModOwnershipLookupAdapter>();
        services.AddHostedService<OrderCleanupBackgroundService>();
        return services;
    }

    public static RouteGroupBuilder MapMonetizationEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        api.MapGet("/plans", async (IMonetizationService service, CancellationToken ct) =>
        {
            var result = await service.ListPlansAsync(ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Monetization & Quotas").AllowAnonymous();

        api.MapGet("/quotas/me", async (ICurrentUser user, IMonetizationService service, CancellationToken ct) =>
        {
            var result = await service.GetQuotaAsync(user.UserId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Monetization & Quotas").AllowAnonymous();

        var donations = api.MapGroup("/donations").WithTags("Monetization & Quotas");

        donations.MapGet("/authors/{authorUserId:guid}/links", async (Guid authorUserId, IMonetizationService service, CancellationToken ct) =>
        {
            var result = await service.ListDonationLinksAsync(authorUserId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        donations.MapPost("/links", async (AddDonationLinkRequest request, ICurrentUser user, IMonetizationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.AddDonationLinkAsync(user.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created("/api/v1/donations/links", result.Value) : mapResult(result);
        }).RequireAuthorization();

        donations.MapGet("/wallet", async (ICurrentUser user, IMonetizationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.GetWalletAsync(user.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        donations.MapPost("/award", async (AwardDonationPointsRequest request, IMonetizationService service, CancellationToken ct) =>
        {
            var result = await service.AwardPointsAsync(request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        donations.MapPost("/mods/{modId:guid}/tip", async (Guid modId, long points, ICurrentUser user, IMonetizationService service, CancellationToken ct) =>
        {
            if (user.UserId is null) return Results.Unauthorized();
            var result = await service.TipAuthorAsync(user.UserId.Value, modId, points, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        api.MapCommerceEndpoints(mapResult);

        return api;
    }
}
