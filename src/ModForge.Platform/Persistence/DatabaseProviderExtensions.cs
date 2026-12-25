using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ModForge.Platform.Options;

namespace ModForge.Platform.Persistence;

public static class DatabaseProviderExtensions
{
    public static DbContextOptionsBuilder UseModForgeDatabase(
        this DbContextOptionsBuilder optionsBuilder,
        DatabaseOptions databaseOptions,
        string schema)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(databaseOptions);

        if (string.Equals(databaseOptions.Provider, DatabaseOptions.PostgreSqlProvider, StringComparison.OrdinalIgnoreCase))
        {
            var rawConn = string.IsNullOrWhiteSpace(databaseOptions.ConnectionString)
                ? Environment.GetEnvironmentVariable("DATABASE_URL") ?? string.Empty
                : databaseOptions.ConnectionString;
            var normalized = NormalizePostgreSqlConnectionString(rawConn);
            return optionsBuilder.UseNpgsql(
                normalized,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schema));
        }

        EnsureSqliteDirectoryExists(databaseOptions.ConnectionString);
        return optionsBuilder.UseSqlite(
            databaseOptions.ConnectionString,
            sqlite => sqlite.MigrationsHistoryTable($"__EFMigrationsHistory_{schema}"));
    }

    public static async Task EnsureModuleSchemaCreatedAsync(
        this DbContext dbContext,
        string schema,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        var creator = dbContext.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }

        var isPostgreSql = dbContext.IsPostgreSql();
        if (isPostgreSql)
        {
            var schemaSql = $"CREATE SCHEMA IF NOT EXISTS \"{schema.Replace("\"", string.Empty, StringComparison.Ordinal)}\";";
            await dbContext.Database.ExecuteSqlRawAsync(schemaSql, cancellationToken);
        }
        else
        {
            await dbContext.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
            await dbContext.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout=5000;", cancellationToken);

            if (dbContext.Database.GetMigrations().Any())
            {
                await dbContext.Database.MigrateAsync(cancellationToken);
                return;
            }
        }

        var script = dbContext.Database.GenerateCreateScript();
        var statements = SplitSqlStatements(script);

        foreach (var rawStatement in statements)
        {
            var sql = MakeIdempotent(rawStatement, isPostgreSql);
            if (!string.IsNullOrWhiteSpace(sql))
            {
                await dbContext.Database.ExecuteSqlRawAsync(sql, cancellationToken);
            }
        }
    }

    public static async Task EnsureSqliteColumnAsync(
        this DbContext dbContext,
        string tableName,
        string columnName,
        string columnSql,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (dbContext.IsPostgreSql())
        {
            return;
        }

        if (!IsSafeIdentifier(tableName) || !IsSafeIdentifier(columnName))
        {
            throw new ArgumentException("Invalid SQLite table or column identifier.");
        }

        if (string.IsNullOrWhiteSpace(columnSql) || columnSql.Contains(';', StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid SQLite column definition.", nameof(columnSql));
        }

        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var tableExists = false;
            var columnExists = false;

            await using (var pragmaCmd = connection.CreateCommand())
            {
                pragmaCmd.CommandText = $"PRAGMA table_info(\"{tableName}\");";
                await using var reader = await pragmaCmd.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    tableExists = true;
                    if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    {
                        columnExists = true;
                        break;
                    }
                }
            }

            if (!tableExists || columnExists)
            {
                return;
            }

            await using var alterCmd = connection.CreateCommand();
            alterCmd.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{columnName}\" {columnSql};";
            await alterCmd.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static bool IsSafeIdentifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!(char.IsAsciiLetter(value[0]) || value[0] == '_'))
        {
            return false;
        }

        return value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');
    }

    public static IEnumerable<string> SplitSqlStatements(string script)
    {
        var current = new List<string>();
        var inDollarQuote = false;
        string? activeDollarTag = null;

        foreach (var line in script.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!inDollarQuote && trimmed == "GO")
            {
                if (current.Count > 0)
                {
                    yield return string.Join('\n', current);
                    current.Clear();
                }

                continue;
            }

            current.Add(line);

            var index = 0;
            while (index < trimmed.Length)
            {
                if (inDollarQuote && activeDollarTag is not null)
                {
                    var closeIdx = trimmed.IndexOf(activeDollarTag, index, StringComparison.Ordinal);
                    if (closeIdx < 0)
                    {
                        break;
                    }

                    var tagLength = activeDollarTag.Length;
                    inDollarQuote = false;
                    activeDollarTag = null;
                    index = closeIdx + tagLength;
                    continue;
                }

                var tag = TryReadDollarTag(trimmed, index, out var endIdx);
                if (tag is not null)
                {
                    inDollarQuote = true;
                    activeDollarTag = tag;
                    index = endIdx + 1;
                    continue;
                }

                index++;
            }

            if (!inDollarQuote && trimmed.EndsWith(';'))
            {
                yield return string.Join('\n', current);
                current.Clear();
            }
        }

        if (current.Count > 0)
        {
            yield return string.Join('\n', current);
        }
    }

    private static string? TryReadDollarTag(string text, int index, out int closingDollarIndex)
    {
        closingDollarIndex = -1;
        if (text[index] != '$')
        {
            return null;
        }

        var end = index + 1;
        while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }

        if (end < text.Length && text[end] == '$')
        {
            closingDollarIndex = end;
            return text[index..(end + 1)];
        }

        return null;
    }

    private static string MakeIdempotent(string statement, bool isPostgreSql)
    {
        var trimmed = statement.Trim();
        if (trimmed.StartsWith("CREATE TABLE ", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            return "CREATE TABLE IF NOT EXISTS " + trimmed["CREATE TABLE ".Length..];
        }

        if (trimmed.StartsWith("CREATE UNIQUE INDEX ", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            return "CREATE UNIQUE INDEX IF NOT EXISTS " + trimmed["CREATE UNIQUE INDEX ".Length..];
        }

        if (trimmed.StartsWith("CREATE INDEX ", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            return "CREATE INDEX IF NOT EXISTS " + trimmed["CREATE INDEX ".Length..];
        }

        if (isPostgreSql && trimmed.StartsWith("CREATE SCHEMA ", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            return "CREATE SCHEMA IF NOT EXISTS " + trimmed["CREATE SCHEMA ".Length..];
        }

        return trimmed;
    }

    public static bool IsPostgreSql(this DbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        return string.Equals(dbContext.Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.OrdinalIgnoreCase);
    }

    public static void ApplyModuleSchema(this ModelBuilder modelBuilder, DbContext dbContext, string schema)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(dbContext);

        if (dbContext.IsPostgreSql())
        {
            modelBuilder.HasDefaultSchema(schema);
            return;
        }

        ApplySqliteConverters(modelBuilder);
    }

    private static void ApplySqliteConverters(ModelBuilder modelBuilder)
    {
        var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
            value => value.UtcTicks,
            ticks => new DateTimeOffset(ticks, TimeSpan.Zero));

        var nullableDateTimeOffsetConverter = new ValueConverter<DateTimeOffset?, long?>(
            value => value.HasValue ? value.Value.UtcTicks : null,
            ticks => ticks.HasValue ? new DateTimeOffset(ticks.Value, TimeSpan.Zero) : null);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTimeOffset))
                {
                    property.SetValueConverter(dateTimeOffsetConverter);
                }
                else if (property.ClrType == typeof(DateTimeOffset?))
                {
                    property.SetValueConverter(nullableDateTimeOffsetConverter);
                }
            }
        }
    }

    public static string NormalizePostgreSqlConnectionString(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var trimmed = connectionString.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var uri = new Uri(trimmed);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : string.Empty;
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var port = uri.Port > 0 ? uri.Port : 5432;

        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = port,
            Database = string.IsNullOrWhiteSpace(database) ? "neondb" : database,
            Username = username,
            Password = password,
            SslMode = Npgsql.SslMode.Require
        };

        return builder.ConnectionString;
    }

    private static void EnsureSqliteDirectoryExists(string connectionString)
    {
        const string dataSourceKey = "Data Source=";
        var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var dataSourcePart = parts.FirstOrDefault(p => p.StartsWith(dataSourceKey, StringComparison.OrdinalIgnoreCase));
        if (dataSourcePart is null)
        {
            return;
        }

        var dbPath = dataSourcePart[dataSourceKey.Length..].Trim();
        if (string.IsNullOrWhiteSpace(dbPath) || dbPath.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var directory = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
