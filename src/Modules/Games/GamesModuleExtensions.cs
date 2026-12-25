using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Modules.Games.Application;
using ModForge.Modules.Games.Contracts;
using ModForge.Modules.Games.Infrastructure;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Games;

public static class GamesModuleExtensions
{
    public static IServiceCollection AddGamesModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<GamesDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Games));

        services.AddScoped<IGameService, GameService>();
        services.AddScoped<IGameLookupService, GameLookupService>();
        return services;
    }

    public static RouteGroupBuilder MapGamesEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult)
    {
        var games = api.MapGroup("/games").WithTags("Games");

        games.MapGet("/", async (int? page, int? pageSize, string? q, IGameService service, CancellationToken ct) =>
        {
            var result = await service.ListAsync(new PagedRequest(page ?? 1, pageSize ?? 20), q, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        games.MapGet("/{slug}", async (string slug, IGameService service, CancellationToken ct) =>
        {
            var result = await service.GetBySlugAsync(slug, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        games.MapPost("/", async (CreateGameRequest request, IGameService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/games/{result.Value.Slug}", result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        games.MapPost("/{slug}/categories", async (string slug, CreateCategoryRequest request, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AddCategoryAsync(slug, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/games/{slug}", result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        games.MapPost("/{slug}/versions", async (string slug, CreateGameVersionRequest request, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AddVersionAsync(slug, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/games/{slug}", result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        games.MapPost("/{slug}/tags", async (string slug, CreateGameTagRequest request, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AddTagAsync(slug, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/games/{slug}", result.Value) : mapResult(result);
        }).RequireAuthorization(PolicyNames.RequireAdmin);

        var adminGames = api.MapGroup("/admin/games").WithTags("Admin - Games").RequireAuthorization(PolicyNames.RequireAdmin);

        adminGames.MapGet("/", async (string? q, bool? includeDeleted, int? page, int? pageSize, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AdminListAsync(q, includeDeleted ?? false, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminGames.MapPut("/{id:guid}", async (Guid id, UpdateGameRequest request, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AdminUpdateAsync(id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminGames.MapDelete("/{id:guid}", async (Guid id, IGameService service, CancellationToken ct) =>
        {
            var result = await service.AdminDeleteAsync(id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        return api;
    }
}
