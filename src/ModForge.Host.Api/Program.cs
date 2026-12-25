using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ModForge.Host.Api.Endpoints;
using ModForge.Host.Api.Infrastructure;
using ModForge.Platform.Outbox;
using ModForge.Modules.Collections;
using ModForge.Modules.Community;
using ModForge.Modules.CreatorStudio;
using ModForge.Modules.Files;
using ModForge.Modules.Forum;
using ModForge.Modules.Games;
using ModForge.Modules.Identity;
using ModForge.Modules.Moderation;
using ModForge.Modules.ModManagerApi;
using ModForge.Modules.Mods;
using ModForge.Modules.Monetization;
using ModForge.Modules.Notifications;
using ModForge.Modules.Search;
using ModForge.Platform;
using ModForge.Platform.Options;
using ModForge.SharedKernel.Results;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, services, config) =>
    config.ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSignalR();

builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation());

var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
builder.Services.AddCors(options =>
{
    options.AddPolicy("ModForgeWeb", policy =>
        policy.WithOrigins(corsOptions.AllowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, "X-Content-SHA256", "Content-Disposition")
            .AllowCredentials());
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "global",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])
    .AddCheck<StorageHealthCheck>("storage", tags: ["ready"]);

builder.Services.AddScoped<IIntegrationEventHandler, OrderRefundedNotificationHandler>();

// Register Platform & all 13 Modular Monolith modules
builder.Services.AddModForgePlatform(builder.Configuration);
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddGamesModule(builder.Configuration);
builder.Services.AddModsModule(builder.Configuration);
builder.Services.AddFilesModule(builder.Configuration);
builder.Services.AddSearchModule(builder.Configuration);
builder.Services.AddModManagerApiModule();
builder.Services.AddModerationModule(builder.Configuration);
builder.Services.AddCreatorStudioModule(builder.Configuration);
builder.Services.AddNotificationsModule(builder.Configuration);
builder.Services.AddCommunityModule(builder.Configuration);
builder.Services.AddCollectionsModule(builder.Configuration);
builder.Services.AddForumModule(builder.Configuration);
builder.Services.AddMonetizationModule(builder.Configuration);

var app = builder.Build();

var dbOptions = app.Configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
if (!EF.IsDesignTime)
{
    await DatabaseBootstrapper.InitializeAndSeedAsync(
        app.Services,
        dbOptions.AutoCreateSchema,
        dbOptions.SeedDemoData);
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseSerilogRequestLogging();
app.UseCors("ModForgeWeb");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference("/docs").AllowAnonymous();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthResponseWriter.WriteJsonAsync
}).AllowAnonymous();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthResponseWriter.WriteJsonAsync
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthResponseWriter.WriteJsonAsync
}).AllowAnonymous();
app.MapHub<NotificationsHub>("/hubs/notifications");

static IResult MapResult(Result result) => result.ToProblemResult();
static IResult MapGeneric(Result<object> result) => result.ToProblemResult();

var api = app.MapGroup("/api/v1");
api.MapIdentityEndpoints(MapResult, MapGeneric);
api.MapGamesEndpoints(MapResult);
api.MapModsEndpoints(MapResult);
api.MapFilesEndpoints(MapResult);
api.MapSearchEndpoints(MapResult);
api.MapModManagerEndpoints(MapResult);
api.MapModerationEndpoints(MapResult);
api.MapCreatorStudioEndpoints(MapResult);
api.MapNotificationsEndpoints(MapResult);
api.MapCommunityEndpoints(MapResult);
api.MapCollectionsEndpoints(MapResult);
api.MapForumEndpoints(MapResult);
api.MapMonetizationEndpoints(MapResult);
api.MapAuditEndpoints();

if (app.Environment.IsDevelopment())
{
    api.MapGet("/auth/dev-demo-accounts", (IConfiguration config) =>
    {
        var standardAccounts = new List<object>();
        var adminAccounts = new List<object>();

        var memberPassword = config["Seed:DemoMemberPassword"];
        if (!string.IsNullOrWhiteSpace(memberPassword))
        {
            standardAccounts.Add(new
            {
                role = "Member",
                labelTr = "Oyuncu (Üye)",
                labelEn = "Player (Member)",
                email = string.IsNullOrWhiteSpace(config["Seed:DemoMemberEmail"]) ? "player@modforge.local" : config["Seed:DemoMemberEmail"]!.Trim(),
                userName = string.IsNullOrWhiteSpace(config["Seed:DemoMemberUserName"]) ? "player_demo" : config["Seed:DemoMemberUserName"]!.Trim(),
                password = memberPassword
            });
        }

        var authorPassword = config["Seed:DemoAuthorPassword"];
        if (!string.IsNullOrWhiteSpace(authorPassword))
        {
            standardAccounts.Add(new
            {
                role = "ModAuthor",
                labelTr = "Mod Yapımcısı (Creator)",
                labelEn = "Mod Author (Creator)",
                email = string.IsNullOrWhiteSpace(config["Seed:DemoAuthorEmail"]) ? "elena@modforge.local" : config["Seed:DemoAuthorEmail"]!.Trim(),
                userName = string.IsNullOrWhiteSpace(config["Seed:DemoAuthorUserName"]) ? "elena_modder" : config["Seed:DemoAuthorUserName"]!.Trim(),
                password = authorPassword
            });
        }

        var adminPassword = config["Seed:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminPassword))
        {
            adminAccounts.Add(new
            {
                role = "Admin",
                labelTr = "Yönetici (Admin)",
                labelEn = "Administrator (Admin)",
                email = string.IsNullOrWhiteSpace(config["Seed:AdminEmail"]) ? "admin@modforge.local" : config["Seed:AdminEmail"]!.Trim(),
                userName = string.IsNullOrWhiteSpace(config["Seed:AdminUserName"]) ? "admin" : config["Seed:AdminUserName"]!.Trim(),
                password = adminPassword
            });
        }

        return Results.Ok(new { standardAccounts, adminAccounts });
    }).AllowAnonymous().WithTags("Identity - Auth");

    app.MapHangfireDashboard("/jobs");
}

await app.RunAsync();

public partial class Program;
