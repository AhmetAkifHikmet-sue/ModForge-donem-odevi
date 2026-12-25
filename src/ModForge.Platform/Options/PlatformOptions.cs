namespace ModForge.Platform.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string SqliteProvider = "Sqlite";
    public const string PostgreSqlProvider = "PostgreSql";

    public string Provider { get; set; } = SqliteProvider;
    public string ConnectionString { get; set; } = "Data Source=App_Data/modforge.db";
    public bool AutoCreateSchema { get; set; } = true;
    public bool SeedDemoData { get; set; } = true;
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    public const string LocalProvider = "Local";
    public const string S3Provider = "S3";

    public string Provider { get; set; } = LocalProvider;
    public string LocalBasePath { get; set; } = "App_Data/storage";
    public string BucketName { get; set; } = "modforge-files";
    public string? ServiceUrl { get; set; }
    public string Region { get; set; } = "us-east-1";
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public bool ForcePathStyle { get; set; } = true;
    public long MaxFileSizeBytes { get; set; } = 2L * 1024 * 1024 * 1024;
    public int SignedUrlExpiryMinutes { get; set; } = 15;
}

public sealed class SearchOptions
{
    public const string SectionName = "Search";
    public const string FallbackProvider = "DatabaseFallback";
    public const string MeilisearchProvider = "Meilisearch";

    public string Provider { get; set; } = FallbackProvider;
    public string? Url { get; set; }
    public string? ApiKey { get; set; }
    public string ModsIndexName { get; set; } = "mods";
    public string GamesIndexName { get; set; } = "games";
}

public sealed class VirusScanOptions
{
    public const string SectionName = "VirusScan";
    public const string StubProvider = "Stub";
    public const string ClamAvProvider = "ClamAv";
    public const string VirusTotalProvider = "VirusTotal";

    public string Provider { get; set; } = StubProvider;
    public string ClamAvHost { get; set; } = "localhost";
    public int ClamAvPort { get; set; } = 3310;
    public string? VirusTotalApiKey { get; set; }
    public string VirusTotalBaseUrl { get; set; } = "https://www.virustotal.com/api/v3";
}

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "ModForge";
    public string Audience { get; set; } = "ModForge.Web";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 14;
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string HmacSigningKey { get; set; } = string.Empty;
    public bool RequireFirstModApproval { get; set; }
    public int NxmTokenExpiryMinutes { get; set; } = 10;
    public string[] AllowedUploadExtensions { get; set; } =
    [
        ".zip", ".7z", ".rar", ".tar", ".gz", ".pak", ".esp", ".esm", ".esl", ".dll", ".mod", ".txt", ".md"
    ];
}

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";
    public const string LoggingProvider = "Logging";
    public const string SmtpProvider = "Smtp";

    public string Provider { get; set; } = LoggingProvider;
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public bool UseSsl { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "noreply@modforge.local";
    public string FromName { get; set; } = "ModForge";
}

public sealed class CorsOptions
{
    public const string SectionName = "Cors";
    public string[] AllowedOrigins { get; set; } = ["http://localhost:3000", "http://127.0.0.1:3000"];
}

public sealed class MonetizationOptions
{
    public const string SectionName = "Monetization";

    public string Currency { get; set; } = "USD";
    public int CreatorSharePercent { get; set; } = 85;
    public long MinPayoutCents { get; set; } = 1000;
    public int PendingOrderTimeoutMinutes { get; set; } = 30;
    public int CleanupIntervalMinutes { get; set; } = 5;
}

public sealed class PaymentOptions
{
    public const string SectionName = "Payment";
    public const string DemoProvider = "Demo";
    public const string IyzicoProvider = "Iyzico";

    public string Provider { get; set; } = DemoProvider;
    public string? IyzicoApiKey { get; set; }
    public string? IyzicoSecretKey { get; set; }
    public string? IyzicoBaseUrl { get; set; }
}
