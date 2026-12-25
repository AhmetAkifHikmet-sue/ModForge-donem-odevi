using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;

namespace ModForge.Platform.Outbox;

public sealed class OutboxWriter(
    PlatformDbContext dbContext,
    IClock clock) : IOutboxWriter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var message = new OutboxMessage
        {
            Id = integrationEvent.EventId == Guid.Empty ? Guid.NewGuid() : integrationEvent.EventId,
            EventType = integrationEvent.EventType,
            PayloadJson = JsonSerializer.Serialize(integrationEvent, SerializerOptions),
            OccurredAtUtc = integrationEvent.OccurredAtUtc == default ? clock.UtcNow : integrationEvent.OccurredAtUtc
        };

        dbContext.OutboxMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

public sealed class OutboxProcessor(
    PlatformDbContext dbContext,
    IEnumerable<IIntegrationEventHandler> handlers,
    IClock clock,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    private const int MaxRetries = 5;

    public async Task<int> ProcessPendingAsync(int batchSize = 50, CancellationToken cancellationToken = default)
    {
        var pending = await dbContext.OutboxMessages
            .Where(x => x.ProcessedAtUtc == null && x.RetryCount < MaxRetries)
            .OrderBy(x => x.OccurredAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return 0;
        }

        var handlerLookup = handlers.GroupBy(h => h.EventType, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var processedCount = 0;

        foreach (var message in pending)
        {
            if (!handlerLookup.TryGetValue(message.EventType, out var eventHandlers) || eventHandlers.Count == 0)
            {
                message.ProcessedAtUtc = clock.UtcNow;
                processedCount++;
                continue;
            }

            try
            {
                foreach (var handler in eventHandlers)
                {
                    await handler.HandleAsync(message.PayloadJson, cancellationToken);
                }

                message.ProcessedAtUtc = clock.UtcNow;
                message.LastError = null;
                processedCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.RetryCount++;
                message.LastError = ex.Message.Length > 1900 ? ex.Message[..1900] : ex.Message;
                logger.LogError(ex, "Outbox event dispatch failed for {EventType} ({MessageId}), retry {RetryCount}.",
                    message.EventType, message.Id, message.RetryCount);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return processedCount;
    }
}

public sealed class OutboxDispatcherHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxDispatcherHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
                await processor.ProcessPendingAsync(50, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in OutboxDispatcherHostedService.");
            }
        }
    }
}
