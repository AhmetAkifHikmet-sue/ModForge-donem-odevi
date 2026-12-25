using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Mods.Application;
using ModForge.Modules.Mods.Contracts;
using ModForge.Modules.Mods.Infrastructure;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Mods;

public static class ModsModuleExtensions
{
    public static IServiceCollection AddModsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<ModsDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Mods));

        services.AddScoped<IModService, ModService>();
        services.AddScoped<IModLookupService, ModLookupService>();
        return services;
    }

    public static RouteGroupBuilder MapModsEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        api.MapGet("/games/{gameSlug}/mods", async (
            string gameSlug, string? q, Guid? categoryId, string? tag, string? gameVersion,
            bool? includeAdult, bool? isPaid, string? sortBy, int? page, int? pageSize,
            IModService service, CancellationToken ct) =>
        {
            var filter = new ModFilterRequest(q, categoryId, tag, gameVersion, includeAdult ?? false, sortBy ?? "popular", page ?? 1, pageSize ?? 20, isPaid);
            var result = await service.ListByGameAsync(gameSlug, filter, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Mods").AllowAnonymous();

        api.MapGet("/games/{gameSlug}/mods/{modSlug}", async (
            string gameSlug, string modSlug, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            var includeNonPublished = currentUser.IsInRole(ModRoles.Moderator) || currentUser.IsInRole(ModRoles.Admin);
            var result = await service.GetBySlugAsync(gameSlug, modSlug, includeNonPublished, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).WithTags("Mods").AllowAnonymous();

        var mods = api.MapGroup("/mods").WithTags("Mods");

        mods.MapGet("/{id:guid}", async (Guid id, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            var includeNonPublished = currentUser.IsInRole(ModRoles.Moderator) || currentUser.IsInRole(ModRoles.Admin);
            var result = await service.GetByIdAsync(id, includeNonPublished, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        mods.MapGet("/mine", async (int? page, int? pageSize, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.ListByAuthorAsync(currentUser.UserId.Value, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/", async (CreateModRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.CreateAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{result.Value.Id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPut("/{id:guid}", async (Guid id, UpdateModRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var isMod = currentUser.IsInRole(ModRoles.Moderator) || currentUser.IsInRole(ModRoles.Admin);
            var result = await service.UpdateAsync(id, currentUser.UserId.Value, isMod, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/{id:guid}/publish", async (Guid id, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var isMod = currentUser.IsInRole(ModRoles.Moderator) || currentUser.IsInRole(ModRoles.Admin);
            var result = await service.PublishAsync(id, currentUser.UserId.Value, isMod, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/{id:guid}/files", async (Guid id, RegisterModFileRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var isMod = currentUser.IsInRole(ModRoles.Moderator) || currentUser.IsInRole(ModRoles.Admin);
            var result = await service.RegisterFileAsync(id, currentUser.UserId.Value, isMod, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/{id:guid}/dependencies", async (Guid id, AddDependencyRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.AddDependencyAsync(id, currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/{id:guid}/conflicts", async (Guid id, AddConflictRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.AddConflictAsync(id, currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPost("/{id:guid}/media", async (Guid id, AddMediaRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.AddMediaAsync(id, currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/mods/{id}", result.Value) : mapResult(result);
        }).RequireAuthorization();

        mods.MapPut("/{id:guid}/translations", async (Guid id, UpsertTranslationRequest request, ICurrentUser currentUser, IModService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.UpsertTranslationAsync(id, currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).RequireAuthorization();

        var adminMods = api.MapGroup("/admin/mods").WithTags("Admin - Mods").RequireAuthorization(PolicyNames.RequireAdmin);

        adminMods.MapGet("/", async (string? q, string? gameSlug, bool? includeDeleted, int? page, int? pageSize, IModService service, CancellationToken ct) =>
        {
            var result = await service.AdminListModsAsync(q, gameSlug, includeDeleted ?? false, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminMods.MapPut("/{id:guid}", async (Guid id, AdminUpdateModRequest request, IModService service, CancellationToken ct) =>
        {
            var result = await service.AdminUpdateModAsync(id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminMods.MapDelete("/{id:guid}", async (Guid id, IModService service, CancellationToken ct) =>
        {
            var result = await service.AdminDeleteModAsync(id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        adminMods.MapDelete("/{modId:guid}/files/{fileId:guid}", async (Guid modId, Guid fileId, IModService service, CancellationToken ct) =>
        {
            var result = await service.AdminDeleteModFileAsync(modId, fileId, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        return api;
    }
}
