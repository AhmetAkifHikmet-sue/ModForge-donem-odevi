using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Monetization.Domain;
using ModForge.Platform.Options;
using ModForge.SharedKernel.Abstractions;

namespace ModForge.Modules.Monetization.Infrastructure;

public sealed class ModAccessEntitlementChecker(MonetizationDbContext dbContext) : IModEntitlementChecker
{
    public Task<bool> HasModAccessAsync(Guid userId, Guid modId, CancellationToken cancellationToken = default) =>
        dbContext.UserLibraries
            .AsNoTracking()
            .AnyAsync(l => l.UserId == userId && l.ModId == modId && !l.IsRevoked, cancellationToken);
}

public sealed class ModOwnershipLookupAdapter(MonetizationDbContext dbContext) : IModOwnershipLookup
{
    public async Task<IReadOnlyDictionary<Guid, int>> GetOwnedModCountsForModsAsync(
        IReadOnlyCollection<Guid> modIds,
        CancellationToken cancellationToken = default)
    {
        if (modIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var rows = await dbContext.UserLibraries
            .AsNoTracking()
            .Where(l => !l.IsRevoked && modIds.Contains(l.ModId))
            .GroupBy(l => l.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(x => x.UserId, x => x.Count);
    }
}

public sealed class OrderCleanupBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<MonetizationOptions> options,
    IClock clock,
    ILogger<OrderCleanupBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMinutes = Math.Max(1, options.Value.CleanupIntervalMinutes);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MonetizationDbContext>();
                var cutoff = clock.UtcNow.AddMinutes(-Math.Max(1, options.Value.PendingOrderTimeoutMinutes));

                var staleOrders = await db.Orders
                    .Where(o => o.Status == OrderStatus.Pending && o.CreatedAtUtc < cutoff)
                    .ToListAsync(stoppingToken);

                if (staleOrders.Count == 0)
                {
                    continue;
                }

                var now = clock.UtcNow;
                foreach (var order in staleOrders)
                {
                    order.Status = OrderStatus.Cancelled;
                    order.Touch(now);

                    if (order.PromoCodeId.HasValue)
                    {
                        await db.PromoCodes
                            .Where(p => p.Id == order.PromoCodeId.Value && p.UsedCount > 0)
                            .ExecuteUpdateAsync(s => s.SetProperty(p => p.UsedCount, p => p.UsedCount - 1), stoppingToken);
                    }
                }

                await db.SaveChangesAsync(stoppingToken);
                logger.LogInformation("Cancelled {Count} stale pending orders older than {Cutoff}.", staleOrders.Count, cutoff);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "OrderCleanupBackgroundService cycle failed.");
            }
        }
    }
}
