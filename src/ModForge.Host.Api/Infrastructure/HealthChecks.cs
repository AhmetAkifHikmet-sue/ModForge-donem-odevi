using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ModForge.Modules.Monetization.Domain;
using ModForge.Modules.Notifications;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.Platform.Storage;

namespace ModForge.Host.Api.Infrastructure;

public sealed class DatabaseHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? HealthCheckResult.Healthy("Database connection succeeded.")
                : HealthCheckResult.Unhealthy("Database connection failed.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Database health check threw an exception.", ex);
        }
    }
}

public sealed class StorageHealthCheck(IObjectStorageService storage) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var isHealthy = await storage.CheckHealthAsync(cancellationToken);
        return isHealthy
            ? HealthCheckResult.Healthy("Object storage is reachable and writable.")
            : HealthCheckResult.Unhealthy("Object storage check failed.");
    }
}

public static class HealthResponseWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static Task WriteJsonAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
                description = entry.Value.Description
            })
        };

        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions), context.RequestAborted);
    }
}

public sealed class OrderRefundedNotificationHandler(
    INotificationPublisher notificationPublisher) : IIntegrationEventHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string EventType => OrderRefundedIntegrationEvent.TypeName;

    public async Task HandleAsync(string payloadJson, CancellationToken cancellationToken = default)
    {
        var evt = JsonSerializer.Deserialize<OrderRefundedIntegrationEvent>(payloadJson, JsonOptions);
        if (evt is null)
        {
            return;
        }

        await notificationPublisher.PublishAsync(
            new SendNotificationDto(
                evt.BuyerUserId,
                "order.refunded",
                $"Sipariş iade edildi: {evt.OrderNumber}",
                $"Siparişiniz iade edildi ve ilgili lisanslar iptal edildi. Neden: {evt.Reason}",
                "/library",
                SendEmail: false),
            cancellationToken);
    }
}
