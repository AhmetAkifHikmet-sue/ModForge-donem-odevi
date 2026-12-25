using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using ModForge.Modules.Identity.Application;
using ModForge.Modules.Identity.Contracts;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Identity.Infrastructure;
using ModForge.Platform.Options;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;
using ModForge.SharedKernel.Pagination;
using ModForge.SharedKernel.Results;

namespace ModForge.Modules.Identity;

public static class IdentityModuleExtensions
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Identity));

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = false;
            options.Password.RequireNonAlphanumeric = false;
        })
        .AddRoles<ApplicationRole>()
        .AddEntityFrameworkStores<IdentityDbContext>()
        .AddDefaultTokenProviders();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidAudience = jwtOptions.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(TokenCrypto.GetJwtSigningKeyBytes(jwtOptions)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyNames.RequireMember, p => p.RequireAuthenticatedUser())
            .AddPolicy(PolicyNames.RequireModAuthor, p => p.RequireRole(ModRoles.ModAuthor, ModRoles.Moderator, ModRoles.Admin))
            .AddPolicy(PolicyNames.RequireModerator, p => p.RequireRole(ModRoles.Moderator, ModRoles.Admin))
            .AddPolicy(PolicyNames.RequireAdmin, p => p.RequireRole(ModRoles.Admin));

        services.AddSingleton<JwtTokenGenerator>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IUserDirectoryService, UserDirectoryService>();
        services.AddScoped<IApiKeyValidator, ApiKeyValidator>();

        return services;
    }

    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder api, Func<Result, IResult> mapResult, Func<Result<object>, IResult> mapGeneric)
    {
        var auth = api.MapGroup("/auth").WithTags("Identity - Auth");

        auth.MapPost("/register", async (RegisterRequest request, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.RegisterAsync(request, ct);
            return result.IsSuccess ? Results.Created("/api/v1/users/me", result.Value) : mapResult(result);
        }).AllowAnonymous();

        auth.MapPost("/login", async (LoginRequest request, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.LoginAsync(request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        auth.MapPost("/refresh", async (RefreshTokenRequest request, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.RefreshAsync(request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        var adminAuth = api.MapGroup("/admin/auth").WithTags("Identity - Admin Auth");

        adminAuth.MapPost("/login", async (LoginRequest request, HttpContext httpContext, IIdentityService service, CancellationToken ct) =>
        {
            var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var result = await service.AdminLoginAsync(request, clientIp, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        }).AllowAnonymous();

        var adminUsers = api.MapGroup("/admin/users").WithTags("Admin - Users").RequireAuthorization(PolicyNames.RequireAdmin);

        adminUsers.MapGet("/", async (string? q, bool? includeDeleted, int? page, int? pageSize, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.AdminListUsersAsync(q, includeDeleted ?? false, new PagedRequest(page ?? 1, pageSize ?? 20), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminUsers.MapPost("/", async (AdminCreateUserRequest request, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.AdminCreateUserAsync(request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/admin/users/{result.Value.Id}", result.Value) : mapResult(result);
        });

        adminUsers.MapPut("/{id:guid}", async (Guid id, AdminUpdateUserRequest request, IIdentityService service, CancellationToken ct) =>
        {
            var result = await service.AdminUpdateUserAsync(id, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminUsers.MapPost("/{id:guid}/toggle-active", async (Guid id, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.AdminToggleUserActiveAsync(currentUser.UserId.Value, id, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        adminUsers.MapDelete("/{id:guid}", async (Guid id, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.AdminDeleteUserAsync(currentUser.UserId.Value, id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        var users = api.MapGroup("/users").WithTags("Identity - Users").RequireAuthorization();

        users.MapGet("/me", async (ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.GetProfileAsync(currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        users.MapPut("/me", async (UpdateProfileRequest request, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.UpdateProfileAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        users.MapPost("/me/change-password", async (ChangePasswordRequest request, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.ChangePasswordAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        users.MapPost("/me/2fa/setup", async (ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.BeginEnableTwoFactorAsync(currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        users.MapPost("/me/2fa/verify", async (VerifyTwoFactorRequest request, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.VerifyAndEnableTwoFactorAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Ok(new { isEnabled = true }) : mapResult(result);
        });

        users.MapGet("/me/external-accounts", async (ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.ListExternalAccountsAsync(currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        users.MapPost("/me/external-accounts", async (LinkExternalAccountRequest request, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.LinkExternalAccountAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created("/api/v1/users/me/external-accounts", result.Value) : mapResult(result);
        });

        users.MapGet("/{userId:guid}", async (Guid userId, IUserDirectoryService directory, CancellationToken ct) =>
        {
            var summary = await directory.GetSummaryAsync(userId, ct);
            return summary is not null ? Results.Ok(summary) : Results.NotFound();
        }).AllowAnonymous();

        var keys = api.MapGroup("/api-keys").WithTags("Identity - API Keys").RequireAuthorization();

        keys.MapGet("/", async (ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.ListApiKeysAsync(currentUser.UserId.Value, ct);
            return result.IsSuccess ? Results.Ok(result.Value) : mapResult(result);
        });

        keys.MapPost("/", async (CreateApiKeyRequest request, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.CreateApiKeyAsync(currentUser.UserId.Value, request, ct);
            return result.IsSuccess ? Results.Created($"/api/v1/api-keys/{result.Value.Key.Id}", result.Value) : mapResult(result);
        });

        keys.MapDelete("/{id:guid}", async (Guid id, ICurrentUser currentUser, IIdentityService service, CancellationToken ct) =>
        {
            if (currentUser.UserId is null) return Results.Unauthorized();
            var result = await service.RevokeApiKeyAsync(currentUser.UserId.Value, id, ct);
            return result.IsSuccess ? Results.NoContent() : mapResult(result);
        });

        _ = mapGeneric;
        return api;
    }

    public static async Task SeedIdentityAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var dbContext = services.GetRequiredService<IdentityDbContext>();
        await dbContext.EnsureModuleSchemaCreatedAsync(ModSchemas.Identity, cancellationToken);

        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        foreach (var role in ModRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new ApplicationRole(role));
            }
        }
    }
}
