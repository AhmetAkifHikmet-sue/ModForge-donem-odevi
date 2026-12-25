using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModForge.Platform.Audit;
using ModForge.Platform.Core;
using ModForge.Platform.Email;
using ModForge.Platform.Localization;
using ModForge.Platform.Options;
using ModForge.Platform.Outbox;
using ModForge.Platform.Persistence;
using ModForge.Platform.Security;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Abstractions;
using ModForge.SharedKernel.Constants;

namespace ModForge.Platform;

public static class PlatformModuleExtensions
{
    public static IServiceCollection AddModForgePlatform(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName);
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.SectionName);
        services.AddOptions<SearchOptions>().BindConfiguration(SearchOptions.SectionName);
        services.AddOptions<VirusScanOptions>().BindConfiguration(VirusScanOptions.SectionName);
        services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.SectionName);
        services.AddOptions<SecurityOptions>().BindConfiguration(SecurityOptions.SectionName);
        services.AddOptions<SmtpOptions>().BindConfiguration(SmtpOptions.SectionName);
        services.AddOptions<CorsOptions>().BindConfiguration(CorsOptions.SectionName);
        services.AddOptions<MonetizationOptions>().BindConfiguration(MonetizationOptions.SectionName);
        services.AddOptions<PaymentOptions>().BindConfiguration(PaymentOptions.SectionName);

        var dbOptions = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        var storageOptions = configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();
        var scanOptions = configuration.GetSection(VirusScanOptions.SectionName).Get<VirusScanOptions>() ?? new VirusScanOptions();
        var smtpOptions = configuration.GetSection(SmtpOptions.SectionName).Get<SmtpOptions>() ?? new SmtpOptions();

        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<ILocalizer, JsonLocalizer>();
        services.AddSingleton<IHmacSigner, HmacSigner>();

        services.AddDbContext<PlatformDbContext>(options =>
            options.UseModForgeDatabase(dbOptions, ModSchemas.Platform));

        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();
        services.AddScoped<PlatformActivityAuditService>();
        services.AddScoped<IActivityAuditService>(sp => sp.GetRequiredService<PlatformActivityAuditService>());
        services.AddScoped<IActivityAuditQueryService>(sp => sp.GetRequiredService<PlatformActivityAuditService>());
        services.AddHostedService<OutboxDispatcherHostedService>();

        if (string.Equals(storageOptions.Provider, StorageOptions.S3Provider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IObjectStorageService, S3ObjectStorageService>();
        }
        else
        {
            services.AddSingleton<IObjectStorageService, LocalDiskStorageService>();
        }

        if (string.Equals(scanOptions.Provider, VirusScanOptions.ClamAvProvider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IVirusScanner, ClamAvVirusScanner>();
        }
        else
        {
            services.AddScoped<IVirusScanner, StubDevVirusScanner>();
        }

        if (string.Equals(smtpOptions.Provider, SmtpOptions.SmtpProvider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddScoped<IEmailSender, LoggingEmailSender>();
        }

        services.AddHangfire(config =>
        {
            config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings();

            if (string.Equals(dbOptions.Provider, DatabaseOptions.PostgreSqlProvider, StringComparison.OrdinalIgnoreCase))
            {
                var rawPg = string.IsNullOrWhiteSpace(dbOptions.ConnectionString)
                    ? Environment.GetEnvironmentVariable("DATABASE_URL") ?? string.Empty
                    : dbOptions.ConnectionString;
                config.UsePostgreSqlStorage(c => c.UseNpgsqlConnection(
                    DatabaseProviderExtensions.NormalizePostgreSqlConnectionString(rawPg)));
            }
            else
            {
                config.UseInMemoryStorage();
            }
        });
        services.AddHangfireServer();

        return services;
    }
}
