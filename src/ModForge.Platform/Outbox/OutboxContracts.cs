using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ModForge.SharedKernel.Abstractions;

namespace ModForge.Platform.Outbox;

public sealed class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EventType { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public int RetryCount { get; set; }
    public string? LastError { get; set; }
}

public sealed class EmailOutboxRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ToAddress { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyText { get; set; } = string.Empty;
    public string Language { get; set; } = "tr";
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAtUtc { get; set; }
    public string? Error { get; set; }
}

public interface IOutboxWriter
{
    Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : class, IIntegrationEvent;
}

public interface IIntegrationEventHandler
{
    string EventType { get; }
    Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default);
}

public interface IOutboxProcessor
{
    Task<int> ProcessPendingAsync(int batchSize = 50, CancellationToken cancellationToken = default);
}
