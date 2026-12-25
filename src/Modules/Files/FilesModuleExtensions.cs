using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Files.Application;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Files.Infrastructure;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Files;

public static class FilesModuleExtensions
{
    public static IServiceCollection AddFilesModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<FilesDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Files));

        services.AddScoped<IFileService, FileService>();
        services.AddScoped<IDownloadHistoryLookup, DownloadHistoryLookup>();
        services.AddScoped<IFileDeliveryService, FileDeliveryService>();
        services.AddScoped<IIntegrationEventHandler, ModFileScanEventHandler>();
        return services;
    }

    public static RouteGroupBuilder MapFilesEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var files = api.MapGroup("/files").WithTags("Files");

        files.MapPost("/uploads/init", async (InitUploadRequest request, ICurrentUser currentUser, IFileService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.InitUploadAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/files/uploads/{result.Value.UploadId}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        files.MapPut("/uploads/{uploadId:guid}/chunks/{chunkIndex:int}", async (
            Guid uploadId, int chunkIndex, HttpRequest httpRequest, ICurrentUser currentUser, IFileService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.UploadChunkAsync(uploadId, chunkIndex, httpRequest.Body, currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        }).RequireAuthorization();

        files.MapPost("/uploads/{uploadId:guid}/complete", async (
            Guid uploadId, ICurrentUser currentUser, IFileService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.CompleteUploadAsync(uploadId, currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        files.MapPost("/{modFileId:guid}/download-link", async (
            Guid modFileId, HttpContext httpContext, ICurrentUser currentUser, IFileService service, CancellationToken ct) =>
        {
            var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var isAdmin = currentUser.IsInRole(ModRoles.Admin);
            var result = await service.CreateDownloadLinkAsync(modFileId, currentUser.UserId, "web", clientIp, isAdmin, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        files.MapGet("/{modFileId:guid}/content", async (
            Guid modFileId, long expires, string sig, HttpContext httpContext, IFileService service, CancellationToken ct) =>
        {
            var result = await service.OpenSignedDownloadAsync(modFileId, expires, sig, ct);
            if (!result.IsSuccess)
            {
                return mapResult(result);
            }

            if (!string.IsNullOrWhiteSpace(result.Value.Sha256Hex))
            {
                httpContext.Response.Headers["X-Content-SHA256"] = result.Value.Sha256Hex;
            }

            return Results.File(result.Value.Stream, result.Value.ContentType, result.Value.FileName);
        }).AllowAnonymous();

        files.MapGet("/{modFileId:guid}/preview", async (Guid modFileId, IFileService service, CancellationToken ct) =>
        {
            var result = await service.PreviewArchiveAsync(modFileId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        files.MapGet("/{modFileId:guid}/scan-logs", async (Guid modFileId, IFileService service, CancellationToken ct) =>
        {
            var result = await service.GetScanLogsAsync(modFileId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireModerator);

        return api;
    }
}
