using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModForge.Modules.Files.Contracts;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Mods.Contracts;
using ModForge.Platform.Options;
using ModForge.Platform.Security;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.ModManagerApi;

public sealed record NxmLinkResponse(string NxmUri, string Token, DateTimeOffset ExpiresAtUtc);
public sealed record ManagerValidateResponse(Guid UserId, string UserName, IReadOnlyList<string> Roles, IReadOnlyList<string> Scopes);

public interface INxmProtocolService
{
    Task<Result<NxmLinkResponse>> GenerateNxmLinkAsync(
        Guid modFileId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Result<DownloadLinkDto>> ResolveNxmDownloadAsync(
        string gameSlug,
        Guid modId,
        Guid modFileId,
        string key,
        long expiresUnix,
        Guid authenticatedUserId,
        CancellationToken cancellationToken = default);
}

public sealed class NxmProtocolService(
    IModLookupService modLookup,
    IFileDeliveryService fileDelivery,
    IHmacSigner signer,
    IOptions<SecurityOptions> securityOptions,
    IClock clock) : INxmProtocolService
{
    public async Task<Result<NxmLinkResponse>> GenerateNxmLinkAsync(
        Guid modFileId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var file = await modLookup.GetFileByIdAsync(modFileId, cancellationToken);
        if (file is null || !file.IsActive)
        {
            return Result.Failure<NxmLinkResponse>(Error.NotFound("file.not_found", "File not found."));
        }

        var mod = await modLookup.GetByIdAsync(file.ModId, cancellationToken);
        if (mod is null)
        {
            return Result.Failure<NxmLinkResponse>(Error.NotFound("mod.not_found", "Mod not found."));
        }

        var expiresAt = clock.UtcNow.AddMinutes(Math.Max(1, securityOptions.Value.NxmTokenExpiryMinutes));
        var expiresUnix = expiresAt.ToUnixTimeSeconds();
        var payload = $"{mod.GameSlug}:{mod.Id:N}:{file.Id:N}:{userId:N}:{expiresUnix}";
        var key = signer.Sign(payload);
        var uri = $"nxm://{mod.GameSlug}/mods/{mod.Id:N}/files/{file.Id:N}?key={key}&expires={expiresUnix}";

        return Result.Success(new NxmLinkResponse(uri, key, expiresAt));
    }

    public async Task<Result<DownloadLinkDto>> ResolveNxmDownloadAsync(
        string gameSlug,
        Guid modId,
        Guid modFileId,
        string key,
        long expiresUnix,
        Guid authenticatedUserId,
        CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.FromUnixTimeSeconds(expiresUnix) <= clock.UtcNow)
        {
            return Result.Failure<DownloadLinkDto>(Error.Unauthorized("nxm.expired", "NXM link has expired."));
        }

        var payload = $"{gameSlug.ToLowerInvariant()}:{modId:N}:{modFileId:N}:{authenticatedUserId:N}:{expiresUnix}";
        if (!signer.Verify(payload, key))
        {
            return Result.Failure<DownloadLinkDto>(Error.Forbidden("nxm.invalid_key", "Invalid NXM signature."));
        }

        var link = await fileDelivery.CreateSignedDownloadLinkAsync(modFileId, authenticatedUserId, cancellationToken);
        return link is null
            ? Result.Failure<DownloadLinkDto>(Error.NotFound("file.not_ready", "File is not ready for download."))
            : Result.Success(link);
    }
}

public static class ModManagerApiModuleExtensions
{
    private const string ApiKeyHeader = "X-Api-Key";

    public static IServiceCollection AddModManagerApiModule(this IServiceCollection services)
    {
        services.AddScoped<INxmProtocolService, NxmProtocolService>();
        return services;
    }

    public static RouteGroupBuilder MapModManagerEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var manager = api.MapGroup("/manager/v1").WithTags("Mod Manager API (nxm://)");

        manager.MapGet("/validate", async (HttpContext ctx, IApiKeyValidator validator, CancellationToken ct) =>
        {
            var rawKey = ctx.Request.Headers[ApiKeyHeader].ToString();
            var validated = await validator.ValidateAsync(rawKey, ct);
            ctx.Response.Headers["X-RateLimit-Limit"] = "120";
            ctx.Response.Headers["X-RateLimit-Remaining"] = "119";

            return validated is null
                ? Results.Unauthorized()
                : Results.Ok(new ManagerValidateResponse(validated.UserId, validated.UserName, validated.Roles, validated.Scopes));
        }).AllowAnonymous();

        manager.MapPost("/files/{fileId:guid}/nxm-link", async (
            Guid fileId, ICurrentUser currentUser, INxmProtocolService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.GenerateNxmLinkAsync(fileId, currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        manager.MapGet("/games/{gameSlug}/mods/{modId:guid}/files/{fileId:guid}/download-link", async (
            string gameSlug, Guid modId, Guid fileId, string key, long expires,
            HttpContext ctx, IApiKeyValidator validator, INxmProtocolService service, CancellationToken ct) =>
        {
            var rawKey = ctx.Request.Headers[ApiKeyHeader].ToString();
            var validated = await validator.ValidateAsync(rawKey, ct);
            if (validated is null) return Results.Unauthorized();

            ctx.Response.Headers["X-RateLimit-Limit"] = "120";
            ctx.Response.Headers["X-RateLimit-Remaining"] = "118";

            var result = await service.ResolveNxmDownloadAsync(gameSlug, modId, fileId, key, expires, validated.UserId, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        manager.MapGet("/games/{gameSlug}/mods/{modSlug}", async (
            string gameSlug, string modSlug, HttpContext ctx, IApiKeyValidator validator, IModLookupService modLookup, CancellationToken ct) =>
        {
            var rawKey = ctx.Request.Headers[ApiKeyHeader].ToString();
            var validated = await validator.ValidateAsync(rawKey, ct);
            if (validated is null) return Results.Unauthorized();

            ctx.Response.Headers["X-RateLimit-Limit"] = "120";
            var mod = await modLookup.GetBySlugAsync(gameSlug, modSlug, ct);
            return mod is not null ? Results.Ok(mod) : Results.NotFound();
        }).AllowAnonymous();

        return api;
    }
}
