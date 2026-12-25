using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Collections;
using ModForge.Modules.Community;
using ModForge.Modules.CreatorStudio;
using ModForge.Modules.Files.Infrastructure;
using ModForge.Modules.Forum;
using ModForge.Modules.Games.Domain;
using ModForge.Modules.Games.Infrastructure;
using ModForge.Modules.Identity;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Identity.Infrastructure;
using ModForge.Modules.Moderation;
using ModForge.Modules.Mods.Domain;
using ModForge.Modules.Mods.Infrastructure;
using ModForge.Modules.Monetization;
using ModForge.Modules.Monetization.Domain;
using ModForge.Modules.Notifications;
using ModForge.Modules.Search;
using ModForge.Platform.Persistence;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Constants;

namespace ModForge.Host.Api.Infrastructure;

public static class DatabaseBootstrapper
{
    private const int TargetFileVersionsPerMod = 6;
    private const int TargetReviewCommentsPerMod = 10;

    private static readonly Dictionary<string, long> ExistingPaidModPrices = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hyperion-cyberware-pack"] = 499,
        ["astralmancer-class"] = 599,
        ["kaer-morhen-4k-textures"] = 699
    };

    public static async Task InitializeAndSeedAsync(
        IServiceProvider rootServices,
        bool autoCreateSchema,
        bool seedDemoData,
        CancellationToken cancellationToken = default)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseBootstrapper");

        if (autoCreateSchema)
        {
            await sp.GetRequiredService<PlatformDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Platform, cancellationToken);
            // Upgrade columns on existing SQLite tables before EnsureModuleSchemaCreatedAsync creates new indexes on them.
            await EnsureSqliteSchemaUpgradesAsync(sp, cancellationToken);

            await sp.SeedIdentityAsync(cancellationToken);
            await sp.GetRequiredService<GamesDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Games, cancellationToken);
            await sp.GetRequiredService<ModsDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Mods, cancellationToken);
            await sp.GetRequiredService<FilesDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Files, cancellationToken);
            await sp.GetRequiredService<SearchDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Search, cancellationToken);
            await sp.GetRequiredService<ModerationDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Moderation, cancellationToken);
            await sp.GetRequiredService<StudioDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Studio, cancellationToken);
            await sp.GetRequiredService<NotificationsDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Notifications, cancellationToken);
            await sp.GetRequiredService<CommunityDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Community, cancellationToken);
            await sp.GetRequiredService<CollectionsDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Collections, cancellationToken);
            await sp.GetRequiredService<ForumDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Forum, cancellationToken);
            await sp.GetRequiredService<MonetizationDbContext>().EnsureModuleSchemaCreatedAsync(ModSchemas.Monetization, cancellationToken);
        }

        await EnsureConfiguredAdminAccountAsync(sp, logger, cancellationToken);

        if (!seedDemoData)
        {
            return;
        }

        var monetizationDb = sp.GetRequiredService<MonetizationDbContext>();
        await SeedPlansAsync(monetizationDb, cancellationToken);
        await SeedForumCategoriesAsync(sp.GetRequiredService<ForumDbContext>(), cancellationToken);

        var gamesDb = sp.GetRequiredService<GamesDbContext>();
        var modsDb = sp.GetRequiredService<ModsDbContext>();
        var communityDb = sp.GetRequiredService<CommunityDbContext>();
        var storage = sp.GetRequiredService<IObjectStorageService>();
        var searchService = sp.GetRequiredService<ISearchService>();

        var author = await EnsureDemoAuthorAsync(sp, logger, cancellationToken);
        await EnsureDemoMemberAsync(sp, logger, cancellationToken);
        var games = await EnsureAllGamesSeededAsync(gamesDb, cancellationToken);
        games = await EnsureAdditionalRealGameVersionsAsync(gamesDb, games, cancellationToken);
        var mods = await EnsureAllModsSeededAsync(modsDb, storage, games, author, cancellationToken);
        await RealModsCatalogSeeder.EnsureRealModsSeededAsync(modsDb, communityDb, storage, games, author, cancellationToken);
        mods = await modsDb.Mods
            .Include(m => m.Files)
            .OrderBy(m => m.GameSlug)
            .ThenBy(m => m.Slug)
            .ToListAsync(cancellationToken);
        await EnsurePaidPricingAsync(modsDb, cancellationToken);
        await BackfillSeedImagesAsync(gamesDb, modsDb, cancellationToken);
        await BackfillModVersionsAndCommentsAsync(modsDb, communityDb, storage, cancellationToken);
        await EnsureSeedArchivePackagesRefreshedAsync(modsDb, storage, cancellationToken);
        await SeedCommunityAndCollectionsAsync(
            communityDb,
            sp.GetRequiredService<CollectionsDbContext>(),
            sp.GetRequiredService<ForumDbContext>(),
            games,
            mods,
            author,
            cancellationToken);
        await SeedPromoCodesAndModPacksAsync(monetizationDb, modsDb, author, cancellationToken);

        await searchService.ReindexAllAsync(cancellationToken);
        logger.LogInformation("Demo data synchronized: {GameCount} games, {ModCount} mods.", games.Count, mods.Count);
    }

    private static async Task EnsureSqliteSchemaUpgradesAsync(IServiceProvider sp, CancellationToken ct)
    {
        var identityDb = sp.GetRequiredService<IdentityDbContext>();
        await identityDb.EnsureSqliteColumnAsync("users", "IsActive", "INTEGER NOT NULL DEFAULT 1", ct);
        await identityDb.EnsureSqliteColumnAsync("users", "IsDeleted", "INTEGER NOT NULL DEFAULT 0", ct);
        await identityDb.EnsureSqliteColumnAsync("users", "DeletedAtUtc", "INTEGER NULL", ct);

        var gamesDb = sp.GetRequiredService<GamesDbContext>();
        await gamesDb.EnsureSqliteColumnAsync("games", "IsDeleted", "INTEGER NOT NULL DEFAULT 0", ct);
        await gamesDb.EnsureSqliteColumnAsync("games", "DeletedAtUtc", "INTEGER NULL", ct);

        var modsDb = sp.GetRequiredService<ModsDbContext>();
        await modsDb.EnsureSqliteColumnAsync("mods", "IsPaid", "INTEGER NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mods", "PriceCents", "INTEGER NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mods", "AverageRating", "REAL NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mods", "ReviewCount", "INTEGER NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mods", "IsDeleted", "INTEGER NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mods", "DeletedAtUtc", "INTEGER NULL", ct);
        await modsDb.EnsureSqliteColumnAsync("mod_files", "IsDeleted", "INTEGER NOT NULL DEFAULT 0", ct);
        await modsDb.EnsureSqliteColumnAsync("mod_files", "DeletedAtUtc", "INTEGER NULL", ct);

        var searchDb = sp.GetRequiredService<SearchDbContext>();
        await searchDb.EnsureSqliteColumnAsync("search_documents", "IsPaid", "INTEGER NOT NULL DEFAULT 0", ct);
        await searchDb.EnsureSqliteColumnAsync("search_documents", "PriceCents", "INTEGER NOT NULL DEFAULT 0", ct);
        await searchDb.EnsureSqliteColumnAsync("search_documents", "AverageRating", "REAL NOT NULL DEFAULT 0", ct);
        await searchDb.EnsureSqliteColumnAsync("search_documents", "ReviewCount", "INTEGER NOT NULL DEFAULT 0", ct);
        await searchDb.EnsureSqliteColumnAsync("search_documents", "PrimaryAuthorId", "TEXT NULL", ct);

        var communityDb = sp.GetRequiredService<CommunityDbContext>();
        await communityDb.EnsureSqliteColumnAsync("mod_comments", "Rating", "INTEGER NULL", ct);

        var forumDb = sp.GetRequiredService<ForumDbContext>();
        await forumDb.EnsureSqliteColumnAsync("direct_messages", "ReadAtUtc", "INTEGER NULL", ct);
        await forumDb.EnsureSqliteColumnAsync("direct_messages", "AttachmentId", "TEXT NULL", ct);
    }

    private static async Task EnsureConfiguredAdminAccountAsync(IServiceProvider sp, ILogger logger, CancellationToken ct)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var adminPassword = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            return;
        }

        var adminEmail = string.IsNullOrWhiteSpace(config["Seed:AdminEmail"])
            ? "admin@modforge.local"
            : config["Seed:AdminEmail"]!.Trim();
        var adminUserName = string.IsNullOrWhiteSpace(config["Seed:AdminUserName"])
            ? "modforge_admin"
            : config["Seed:AdminUserName"]!.Trim();

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var isDevelopment = sp.GetService<IHostEnvironment>()?.IsDevelopment() == true;
        var existing = await userManager.FindByEmailAsync(adminEmail) ?? await userManager.FindByNameAsync(adminUserName);
        if (existing is not null)
        {
            if (!await userManager.IsInRoleAsync(existing, ModRoles.Admin))
            {
                await userManager.AddToRoleAsync(existing, ModRoles.Admin);
            }

            if (isDevelopment && !await userManager.CheckPasswordAsync(existing, adminPassword))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(existing);
                await userManager.ResetPasswordAsync(existing, resetToken, adminPassword);
                logger.LogInformation("Synchronized development administrator password for {AdminEmail}.", existing.Email);
            }

            return;
        }

        var adminUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = adminUserName,
            Email = adminEmail,
            DisplayName = "ModForge Administrator",
            PreferredLanguage = SupportedLanguages.Turkish,
            EmailConfirmed = true,
            IsActive = true
        };

        var created = await userManager.CreateAsync(adminUser, adminPassword);
        if (created.Succeeded)
        {
            await userManager.AddToRolesAsync(adminUser, [ModRoles.Member, ModRoles.Admin]);
            logger.LogInformation("Provisioned configured administrator account {AdminEmail}.", adminEmail);
        }
        else
        {
            logger.LogWarning("Could not provision configured administrator account: {Errors}",
                string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        _ = ct;
    }

    private static async Task<ApplicationUser> EnsureDemoAuthorAsync(IServiceProvider sp, ILogger logger, CancellationToken ct)
    {
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var config = sp.GetRequiredService<IConfiguration>();
        var isDevelopment = sp.GetService<IHostEnvironment>()?.IsDevelopment() == true;
        var authorEmail = string.IsNullOrWhiteSpace(config["Seed:DemoAuthorEmail"])
            ? "elena@modforge.local"
            : config["Seed:DemoAuthorEmail"]!.Trim();
        var authorUserName = string.IsNullOrWhiteSpace(config["Seed:DemoAuthorUserName"])
            ? "elena_modder"
            : config["Seed:DemoAuthorUserName"]!.Trim();
        var configuredPassword = config["Seed:DemoAuthorPassword"];

        var existing = await userManager.FindByNameAsync(authorUserName) ?? await userManager.FindByEmailAsync(authorEmail);
        if (existing is not null)
        {
            if (isDevelopment && !string.IsNullOrWhiteSpace(configuredPassword)
                && !await userManager.CheckPasswordAsync(existing, configuredPassword))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(existing);
                await userManager.ResetPasswordAsync(existing, resetToken, configuredPassword);
                logger.LogInformation("Synchronized development demo author password for {AuthorEmail}.", existing.Email);
            }

            return existing;
        }

        var password = string.IsNullOrWhiteSpace(configuredPassword)
            ? $"Mf!{Guid.NewGuid():N}9a"
            : configuredPassword;

        var author = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = authorUserName,
            Email = authorEmail,
            DisplayName = "Elena Vance",
            Bio = "Environment lighting, UI overhaul and gameplay balance mod creator.",
            PreferredLanguage = SupportedLanguages.Turkish,
            IsVerifiedAuthor = true,
            IsActive = true,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(author, password);
        if (result.Succeeded)
        {
            await userManager.AddToRolesAsync(author, [ModRoles.Member, ModRoles.ModAuthor]);
            logger.LogInformation("Provisioned demo author account {AuthorEmail}.", authorEmail);
        }

        _ = ct;
        return author;
    }

    private static async Task EnsureDemoMemberAsync(IServiceProvider sp, ILogger logger, CancellationToken ct)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var configuredPassword = config["Seed:DemoMemberPassword"];
        if (string.IsNullOrWhiteSpace(configuredPassword))
        {
            return;
        }

        var isDevelopment = sp.GetService<IHostEnvironment>()?.IsDevelopment() == true;
        var memberEmail = string.IsNullOrWhiteSpace(config["Seed:DemoMemberEmail"])
            ? "player@modforge.local"
            : config["Seed:DemoMemberEmail"]!.Trim();
        var memberUserName = string.IsNullOrWhiteSpace(config["Seed:DemoMemberUserName"])
            ? "player_demo"
            : config["Seed:DemoMemberUserName"]!.Trim();

        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await userManager.FindByEmailAsync(memberEmail) ?? await userManager.FindByNameAsync(memberUserName);
        if (existing is not null)
        {
            if (isDevelopment && !await userManager.CheckPasswordAsync(existing, configuredPassword))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(existing);
                await userManager.ResetPasswordAsync(existing, resetToken, configuredPassword);
                logger.LogInformation("Synchronized development demo member password for {MemberEmail}.", existing.Email);
            }

            return;
        }

        var member = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = memberUserName,
            Email = memberEmail,
            DisplayName = "Demo Oyuncu",
            Bio = "ModForge demo oyuncu hesabı.",
            PreferredLanguage = SupportedLanguages.Turkish,
            IsActive = true,
            EmailConfirmed = true
        };

        var result = await userManager.CreateAsync(member, configuredPassword);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(member, ModRoles.Member);
            logger.LogInformation("Provisioned demo member account {MemberEmail}.", memberEmail);
        }
        else
        {
            logger.LogWarning("Could not provision demo member account: {Errors}",
                string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        _ = ct;
    }

    private static async Task<List<Game>> EnsureAdditionalRealGameVersionsAsync(
        GamesDbContext db,
        List<Game> games,
        CancellationToken ct)
    {
        var extraVersionsByGame = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["skyrim-se"] = ["1.7.104", "1.6.1130", "1.6.640"],
            ["cyberpunk-2077"] = ["2.5"],
            ["baldurs-gate-3"] = ["Patch 8"],
            ["minecraft"] = ["26.4", "1.21.1"],
            ["gta-v"] = ["1.0.3889.0"],
            ["stardew-valley"] = ["1.6.14"],
            ["fallout-4"] = ["1.11.240"]
        };

        var added = false;
        foreach (var game in games)
        {
            if (!extraVersionsByGame.TryGetValue(game.Slug, out var extraLabels))
            {
                continue;
            }

            var knownLabels = game.Versions
                .Select(v => v.VersionLabel)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var label in extraLabels)
            {
                if (knownLabels.Contains(label))
                {
                    continue;
                }

                db.Versions.Add(new GameVersion
                {
                    GameId = game.Id,
                    VersionLabel = label,
                    IsLatest = false,
                    ReleasedAtUtc = DateTimeOffset.UtcNow.AddDays(-7)
                });
                knownLabels.Add(label);
                added = true;
            }
        }

        if (added)
        {
            await db.SaveChangesAsync(ct);
            return await db.Games
                .Include(g => g.Categories)
                .Include(g => g.Versions)
                .OrderBy(g => g.SortOrder)
                .ToListAsync(ct);
        }

        return games;
    }

    private static async Task SeedPlansAsync(MonetizationDbContext db, CancellationToken ct)
    {
        if (await db.Plans.AnyAsync(ct)) return;
        db.Plans.AddRange(
            new SubscriptionPlan
            {
                Code = "free",
                NameTr = "Ücretsiz",
                NameEn = "Free",
                MaxSpeedKbps = 3072,
                MaxConcurrentDownloads = 2,
                CanBulkDownloadCollections = false,
                IsAdFree = false,
                MonthlyPriceCents = 0
            },
            new SubscriptionPlan
            {
                Code = "premium",
                NameTr = "Premium",
                NameEn = "Premium",
                MaxSpeedKbps = 102400,
                MaxConcurrentDownloads = 10,
                CanBulkDownloadCollections = true,
                IsAdFree = true,
                MonthlyPriceCents = 699
            });
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedForumCategoriesAsync(ForumDbContext db, CancellationToken ct)
    {
        if (await db.Categories.AnyAsync(ct)) return;
        db.Categories.AddRange(
            new ForumCategory { Slug = "general", NameTr = "Genel Tartışma", NameEn = "General Discussion", Description = "Topluluk duyuruları ve genel oyun sohbetleri.", SortOrder = 1, TopicCount = 1 },
            new ForumCategory { Slug = "mod-dev", NameTr = "Mod Geliştirme", NameEn = "Mod Development", Description = "Araçlar, scriptler, shader ve doku rehberleri.", SortOrder = 2, TopicCount = 0 },
            new ForumCategory { Slug = "load-order", NameTr = "Kurulum ve Yükleme Sırası", NameEn = "Load Order & Help", Description = "Çakışma çözümü ve nxm:// destek başlıkları.", SortOrder = 3, TopicCount = 0 });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<List<Game>> EnsureAllGamesSeededAsync(GamesDbContext db, CancellationToken ct)
    {
        var specs = new List<Game>
        {
            BuildGame("skyrim-se", "Skyrim Special Edition", "Tamriel dünyası için binlerce grafik, arayüz ve oynanış modu.", "RPG", "Bethesda Game Studios", 2016, 1,
                [("graphics", "Grafik", "Graphics"), ("gameplay", "Oynanış", "Gameplay"), ("ui", "Arayüz", "User Interface"), ("overhauls", "Kapsamlı Yenileme", "Overhauls")],
                ["1.6.1170", "1.5.97"],
                ["lore-friendly", "4k", "performance", "immersion"]),
            BuildGame("cyberpunk-2077", "Cyberpunk 2077", "Night City için yeni araçlar, cyberware sistemleri ve görsel iyileştirmeler.", "Action RPG", "CD Projekt Red", 2020, 2,
                [("visuals", "Görseller", "Visuals"), ("vehicles", "Araçlar", "Vehicles"), ("cyberware", "Cyberware", "Cyberware"), ("ui", "Arayüz", "UI")],
                ["2.2", "2.13"],
                ["ray-tracing", "hardcore", "hud", "vehicles"]),
            BuildGame("baldurs-gate-3", "Baldur's Gate 3", "Faerûn macerasını genişleten sınıflar, zarlar, kozmetikler ve yaşam kalitesi modları.", "CRPG", "Larian Studios", 2023, 3,
                [("classes", "Sınıflar", "Classes"), ("cosmetics", "Kozmetik", "Cosmetics"), ("tweaks", "İnce Ayarlar", "Tweaks")],
                ["Patch 7", "Patch 6"],
                ["dnd-5e", "qol", "armor", "companions"]),
            BuildGame("elden-ring", "Elden Ring", "Lands Between için dengeleme, silah, performans ve eşli oyun geliştirmeleri.", "Action RPG", "FromSoftware", 2022, 4,
                [("overhauls", "Yenileme", "Overhauls"), ("weapons", "Silahlar", "Weapons"), ("coop", "Eşli Oyun", "Co-op")],
                ["1.16", "1.12"],
                ["souls", "balance", "multiplayer", "shaders"]),
            BuildGame("witcher-3", "The Witcher 3: Wild Hunt", "Geralt'ın macerası için Next-Gen dokular, dövüş dengesi ve simya paketleri.", "RPG", "CD Projekt Red", 2015, 5,
                [("graphics", "Grafik", "Graphics"), ("combat", "Dövüş", "Combat"), ("alchemy", "Simya", "Alchemy")],
                ["4.04", "1.32"],
                ["next-gen", "lore-friendly", "combat"]),
            BuildGame("minecraft", "Minecraft", "Shader paketleri, çekirdek frameworkler ve hayatta kalma revizyonları.", "Sandbox", "Mojang Studios", 2011, 6,
                [("frameworks", "Altyapı", "Frameworks"), ("combat", "Dövüş", "Combat"), ("graphics", "Grafik", "Graphics")],
                ["1.21.4", "1.20.4"],
                ["shaders", "survival", "qol", "optimization"]),
            BuildGame("gta-v", "Grand Theft Auto V", "Los Santos için gerçekçi HUD, hikâye genişletmeleri ve araç modları.", "Action", "Rockstar Games", 2015, 7,
                [("frameworks", "Altyapı", "Frameworks"), ("ui", "Arayüz", "UI"), ("story", "Hikâye", "Story")],
                ["1.70", "1.69"],
                ["realism", "hud", "story", "scripts"]),
            BuildGame("stardew-valley", "Stardew Valley", "Pelican Town için akıllı arayüz, çiftlik otomasyonu ve yaşam kalitesi paketleri.", "Simulation", "ConcernedApe", 2016, 8,
                [("frameworks", "Altyapı", "Frameworks"), ("qol", "Yaşam Kalitesi", "Quality of Life")],
                ["1.6.15", "1.6.8"],
                ["cozy", "qol", "automation"]),
            BuildGame("bannerlord", "Mount & Blade II: Bannerlord", "Calradia savaş alanları için gelişmiş yapay zekâ ve temel altyapı modları.", "Strategy RPG", "TaleWorlds Entertainment", 2022, 9,
                [("frameworks", "Altyapı", "Frameworks"), ("combat", "Savaş AI", "Combat AI")],
                ["1.2.12", "1.2.9"],
                ["medieval", "combat", "ai", "overhaul"]),
            BuildGame("rdr2", "Red Dead Redemption 2", "Vahşi Batı dünyasını derinleştiren hikâye ve çekirdek mod frameworkleri.", "Action Adventure", "Rockstar Games", 2019, 10,
                [("frameworks", "Altyapı", "Frameworks"), ("world", "Dünya & Hikâye", "World & Story")],
                ["1491.50", "1436.28"],
                ["western", "immersion", "story"]),
            BuildGame("fallout-4", "Fallout 4", "Commonwealth için taktiksel çatışma yapay zekâsı ve mod altyapı araçları.", "Action RPG", "Bethesda Game Studios", 2015, 11,
                [("frameworks", "Altyapı", "Frameworks"), ("combat", "Çatışma", "Combat")],
                ["1.10.984", "1.10.163"],
                ["wasteland", "combat", "ai", "survival"]),
            BuildGame("terraria", "Terraria", "Yeni boss mekanikleri, geliştirilmiş düşman yapay zekâsı ve mod altyapısı.", "Sandbox", "Re-Logic", 2011, 12,
                [("frameworks", "Altyapı", "Frameworks"), ("combat", "Dövüş", "Combat")],
                ["1.4.4.9", "1.4.3.6"],
                ["pixel", "bosses", "combat", "coop"]),

            // 10 Popular Online & Story Games
            BuildGame("world-of-warcraft", "World of Warcraft", "Azeroth baskınları, zindanlar ve arayüz özelleştirmeleri için topluluk eklentileri.", "MMORPG", "Blizzard Entertainment", 2004, 13,
                [("raids", "Baskın & Zindan", "Raids & Dungeons"), ("combat", "Savaş Analizi", "Combat"), ("ui", "Arayüz", "UI")],
                ["Retail 12.x", "Classic Era"],
                ["online", "mmorpg", "raids", "ui"]),
            BuildGame("lethal-company", "Lethal Company", "Eşli korku ve hurda toplama turları için lobi genişletmeleri ve eklenti altyapısı.", "Co-op Horror", "Zeekerss", 2023, 14,
                [("frameworks", "Altyapı", "Frameworks"), ("coop", "Eşli Oyun", "Co-op"), ("content", "İçerik", "Content")],
                ["v69", "v64", "v56"],
                ["online", "coop", "horror", "multiplayer"]),
            BuildGame("valheim", "Valheim", "Viking hayatta kalma dünyası için eşli sunucu iyileştirmeleri ve mod kütüphaneleri.", "Co-op Survival", "Iron Gate Studio", 2021, 15,
                [("frameworks", "Altyapı", "Frameworks"), ("qol", "Yaşam Kalitesi", "Quality of Life")],
                ["0.219.16", "0.217.46"],
                ["online", "coop", "survival", "viking"]),
            BuildGame("palworld", "Palworld", "Palpagos Adaları için Unreal Engine script yükleyici ve yaşam kalitesi araçları.", "Co-op Survival", "Pocketpair", 2024, 16,
                [("frameworks", "Altyapı", "Frameworks"), ("qol", "Yaşam Kalitesi", "Quality of Life")],
                ["0.4.x", "0.3.x"],
                ["online", "coop", "survival", "creature"]),
            BuildGame("ets2", "Euro Truck Simulator 2", "Avrupa yolları ve Convoy/TruckersMP için dev harita genişletmeleri ve kabin paketleri.", "Simulation", "SCS Software", 2012, 17,
                [("maps", "Haritalar", "Maps"), ("accessories", "Aksesuar & Kabin", "Accessories")],
                ["1.53", "1.52", "1.50"],
                ["online", "convoy", "maps", "simulation"]),
            BuildGame("hogwarts-legacy", "Hogwarts Legacy", "Büyücülük dünyası hikâyesi için blueprint mod yükleyici ve FPS iyileştirmeleri.", "Action RPG", "Avalanche Software", 2023, 18,
                [("frameworks", "Altyapı", "Frameworks"), ("performance", "Performans", "Performance")],
                ["Build 1327572", "Build 1140773"],
                ["story", "magic", "performance", "rpg"]),
            BuildGame("starfield", "Starfield", "Settled Systems uzay macerası için script genişletici, envanter arayüzü ve topluluk yaması.", "Sci-Fi RPG", "Bethesda Game Studios", 2023, 19,
                [("frameworks", "Altyapı", "Frameworks"), ("ui", "Arayüz", "UI"), ("patches", "Yamalar", "Patches")],
                ["1.14.74", "1.14.70", "1.12.32"],
                ["story", "sci-fi", "rpg", "qol"]),
            BuildGame("monster-hunter-world", "Monster Hunter: World", "Yeni Dünya avları için eklenti yükleyici, performans yaması ve gerçek zamanlı av arayüzü.", "Co-op Action RPG", "Capcom", 2018, 20,
                [("frameworks", "Altyapı", "Frameworks"), ("performance", "Performans", "Performance"), ("ui", "Arayüz", "UI")],
                ["15.20", "15.11"],
                ["online", "coop", "action", "hunter"]),
            BuildGame("subnautica", "Subnautica", "4546B okyanus hikâyesi için BepInEx ve Nautilus mod geliştirme altyapısı.", "Story Survival", "Unknown Worlds Entertainment", 2018, 21,
                [("frameworks", "Altyapı", "Frameworks"), ("qol", "Yaşam Kalitesi", "Quality of Life")],
                ["Living Large 2.0", "Legacy"],
                ["story", "survival", "ocean"]),
            BuildGame("kingdom-come-deliverance", "Kingdom Come: Deliverance", "Bohemya ortaçağ hikâyesi için kayıt özgürlüğü ve gerçekçi nişan yardımcıları.", "Story RPG", "Warhorse Studios", 2018, 22,
                [("qol", "Yaşam Kalitesi", "Quality of Life"), ("combat", "Nişan & Dövüş", "Combat")],
                ["1.9.6", "1.9.4"],
                ["story", "medieval", "rpg", "realism"])
        };

        var existingSlugs = (await db.Games.IgnoreQueryFilters()
            .Select(g => g.Slug)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = false;
        foreach (var candidate in specs)
        {
            if (existingSlugs.Contains(candidate.Slug))
            {
                continue;
            }

            db.Games.Add(candidate);
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(ct);
        }

        return await db.Games
            .Include(g => g.Categories)
            .Include(g => g.Versions)
            .OrderBy(g => g.SortOrder)
            .ToListAsync(ct);
    }

    private static Game BuildGame(
        string slug, string name, string desc, string genre, string dev, int year, int sort,
        (string Slug, string Tr, string En)[] cats, string[] versions, string[] tags)
    {
        var game = new Game
        {
            Slug = slug,
            Name = name,
            Description = desc,
            CoverImageUrl = $"/images/games/{slug}.jpg",
            BannerImageUrl = $"/images/games/{slug}.jpg",
            Genre = genre,
            Developer = dev,
            ReleaseYear = year,
            SortOrder = sort,
            IsActive = true
        };

        var order = 1;
        foreach (var c in cats)
        {
            game.Categories.Add(new GameCategory { Slug = c.Slug, NameTr = c.Tr, NameEn = c.En, SortOrder = order++ });
        }

        for (var i = 0; i < versions.Length; i++)
        {
            game.Versions.Add(new GameVersion { VersionLabel = versions[i], IsLatest = i == 0, ReleasedAtUtc = DateTimeOffset.UtcNow.AddDays(-30 * (i + 1)) });
        }

        foreach (var t in tags)
        {
            game.Tags.Add(new GameTag { Slug = t, LabelTr = t, LabelEn = t });
        }

        return game;
    }

    private sealed record SeedModSpec(
        string GameSlug,
        string Slug,
        string Title,
        string Summary,
        string Version,
        long Downloads,
        long Unique,
        long Endorse,
        bool Adult,
        bool IsPaid,
        long PriceCents,
        string[] Tags);

    private static async Task<List<Mod>> EnsureAllModsSeededAsync(
        ModsDbContext db,
        IObjectStorageService storage,
        List<Game> games,
        ApplicationUser author,
        CancellationToken ct)
    {
        var specs = new SeedModSpec[]
        {
            new("skyrim-se", "aurora-weather-redux", "Aurora Weather & Lighting Redux", "Doğal gökyüzü geçişleri, hacimsel sis ve düşük FPS kaybıyla yenilenmiş aydınlatma.", "2.4.1", 184200, 94120, 14230, false, false, 0, ["4k", "immersion", "performance"]),
            new("skyrim-se", "nordic-ui-clean", "Nordic Clean UI Suite", "Modern, okunaklı envanter, harita ve hızlı erişim menü yenilemesi.", "3.1.0", 245000, 132000, 19840, false, false, 0, ["performance", "lore-friendly"]),
            new("cyberpunk-2077", "night-city-overdrive-hud", "Night City Overdrive HUD", "Minimalist siber arayüz, özelleştirilebilir mini harita ve araç göstergeleri.", "1.8.2", 96300, 52100, 8740, false, false, 0, ["hud", "ray-tracing"]),
            new("cyberpunk-2077", "hyperion-cyberware-pack", "Hyperion Cyberware Expansion", "18 yeni siber geliştirme, dengelenmiş enerji maliyeti ve özel ses efektleri.", "1.4.0", 64200, 39400, 5120, false, true, 499, ["hardcore", "vehicles"]),
            new("baldurs-gate-3", "astralmancer-class", "Astralmancer Class Pack", "3 alt sınıf ve 24 özgün büyü içeren tam dengelenmiş büyücü sınıfı.", "Patch7-v1.5", 112400, 68200, 10900, false, true, 599, ["dnd-5e", "qol"]),
            new("elden-ring", "grace-tactical-rebalance", "Grace Tactical Combat Rebalance", "Düşman yapay zekâsı, dayanıklılık akışı ve silah ölçeklemesini yeniden düzenler.", "2.0.3", 87500, 48300, 7450, false, false, 0, ["souls", "balance"]),
            new("witcher-3", "kaer-morhen-4k-textures", "Kaer Morhen & Continent 4K Textures", "Performans dostu sıkıştırma ile dünya genelinde keskinleştirilmiş ortam dokuları.", "4.04-r2", 149000, 81400, 12100, false, true, 699, ["next-gen", "lore-friendly"]),
            new("skyrim-se", "mature-tavern-stories", "Crimson Tavern Stories (18+)", "Yetişkin temalı ekstra görev ve diyalog paketi (NSFW kapısı test içeriği).", "1.0.2", 12400, 8100, 1120, true, false, 0, ["immersion"]),

            // 16 new mods across the 7 new games
            new("minecraft", "minecraft-core-framework", "Minecraft Core Framework", "Modern blok/shader eklentileri için hafif ve hızlı mod yükleme çekirdeği.", "1.4.0", 132000, 79500, 9100, false, false, 0, ["optimization", "qol"]),
            new("minecraft", "minecraft-expanded-combat-ai", "Minecraft Expanded Combat AI", "Mob davranışlarını, kuşatma taktiklerini ve patron saldırı kalıplarını güçlendirir.", "2.1.0", 78400, 44200, 6230, false, true, 399, ["survival", "shaders"]),
            new("minecraft", "minecraft-ultra-realism-overhaul", "Minecraft Ultra Realism Overhaul", "Fotogerçekçi ışıklandırma, dinamik bulutlar, su yansımaları ve 4K PBR dokular.", "3.0.2", 168000, 102000, 15400, false, true, 899, ["shaders", "optimization"]),

            new("gta-v", "gta-v-core-framework", "GTA V Core Script Framework", "Los Santos script modları için kararlı bellek yönetimi ve olay kancaları.", "2.2.1", 194000, 118000, 13400, false, false, 0, ["scripts", "realism"]),
            new("gta-v", "gta-v-smart-hud-qol-suite", "GTA V Smart HUD & QoL Suite", "Temiz radar, hız göstergesi ve hızlı envanter/garaj menüleri.", "1.6.4", 88900, 51300, 7020, false, false, 0, ["hud", "realism"]),
            new("gta-v", "gta-v-story-world-expansion", "GTA V Story & World Expansion", "12 yeni hikâye görevi, canlı yan etkinlikler ve yenilenmiş şehir etkileşimleri.", "1.9.0", 74500, 43900, 6810, false, true, 799, ["story", "realism"]),

            new("stardew-valley", "stardew-valley-core-framework", "Stardew Valley Core Framework", "1.6 uyumlu çiftlik modları için performanslı API ve kayıt doğrulama kütüphanesi.", "1.6.5", 145000, 89100, 11200, false, false, 0, ["cozy", "qol"]),
            new("stardew-valley", "stardew-valley-smart-hud-qol-suite", "Stardew Smart HUD & QoL Suite", "Ekin takipçisi, NPC programı hatırlatıcısı ve akıllı sandık sıralama paketi.", "2.0.1", 104000, 62800, 9450, false, true, 299, ["qol", "automation"]),

            new("bannerlord", "bannerlord-core-framework", "Bannerlord Core Mod Framework", "Büyük muharebe modları için güvenli yükleme sırası ve UI enjeksiyon altyapısı.", "1.5.2", 121000, 73400, 8820, false, false, 0, ["medieval", "overhaul"]),
            new("bannerlord", "bannerlord-expanded-combat-ai", "Bannerlord Expanded Combat AI", "Kuşatma formasyonları, süvari kanat manevraları ve geliştirilmiş taktik zekâsı.", "2.4.0", 93600, 54100, 7690, false, true, 549, ["combat", "ai"]),

            new("rdr2", "rdr2-core-framework", "RDR2 Core Modding Framework", "Vahşi Batı modları için düşük gecikmeli script yükleyici ve hata ayıklama konsolu.", "1.3.8", 118500, 70900, 9310, false, false, 0, ["western", "immersion"]),
            new("rdr2", "rdr2-story-world-expansion", "RDR2 Story & World Expansion", "Genişletilmiş ödül avı kontratları, kamp etkileşimleri ve dinamik hava olayları.", "1.7.0", 86200, 49800, 8120, false, true, 749, ["story", "immersion"]),

            new("fallout-4", "fallout-4-core-framework", "Fallout 4 Core Framework", "Commonwealth modları için güncellenmiş Next-Gen script köprüsü ve kaynak yöneticisi.", "1.8.0", 136000, 81500, 9940, false, false, 0, ["wasteland", "survival"]),
            new("fallout-4", "fallout-4-expanded-combat-ai", "Fallout 4 Expanded Combat AI", "Gelişmiş siper alma, grup koordinasyonu ve taktiksel cephane ekonomisi.", "2.2.3", 79300, 46700, 6450, false, true, 449, ["combat", "ai"]),

            new("terraria", "terraria-core-framework", "Terraria Core Framework", "Büyük içerik paketleri için yüksek performanslı eşya ve dünya üretim altyapısı.", "1.4.9", 109400, 65300, 8210, false, false, 0, ["pixel", "coop"]),
            new("terraria", "terraria-expanded-combat-ai", "Terraria Expanded Combat AI", "Yenilenmiş boss fazları, akıllı düşman hareketleri ve dengeli eşli oyun ölçeklemesi.", "1.9.1", 68700, 41200, 5890, false, true, 349, ["bosses", "combat"])
        };

        var gameBySlug = games.ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);
        var existingKeys = (await db.Mods.IgnoreQueryFilters()
            .Select(m => new { m.GameSlug, m.Slug })
            .ToListAsync(ct))
            .Select(x => $"{x.GameSlug}:{x.Slug}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedAny = false;
        foreach (var s in specs)
        {
            if (existingKeys.Contains($"{s.GameSlug}:{s.Slug}"))
            {
                continue;
            }

            if (!gameBySlug.TryGetValue(s.GameSlug, out var game))
            {
                continue;
            }

            var category = game.Categories.FirstOrDefault();
            if (category is null)
            {
                continue;
            }

            var mod = new Mod
            {
                GameId = game.Id,
                GameSlug = game.Slug,
                CategoryId = category.Id,
                Slug = s.Slug,
                Title = s.Title,
                Summary = s.Summary,
                DescriptionMarkdown = $"{s.Summary}\n\nKurulum için arşivi indirin veya **Mod Yöneticisi (`nxm://`)** düğmesini kullanın.\n\nÖne çıkanlar:\n- Temiz virüs taraması doğrulaması\n- Oyun sürümüyle tam uyumluluk\n- Düşük bellek kullanımı",
                ChangelogMarkdown = $"### v{s.Version}\n- Performans ve uyumluluk iyileştirmeleri\n- Küçük görsel düzeltmeler",
                InstallInstructions = "Mod Yöneticisi ile tek tıkla kurun veya arşivi oyun Data klasörüne çıkarın.",
                ThumbnailUrl = $"/images/mods/{s.Slug}.jpg",
                PrimaryAuthorId = author.Id,
                AuthorNameSnapshot = author.DisplayName,
                CurrentVersion = s.Version,
                Status = ModStatus.Published,
                IsAdultContent = s.Adult,
                IsPaid = s.IsPaid,
                PriceCents = s.IsPaid ? s.PriceCents : 0,
                TotalDownloads = s.Downloads,
                UniqueDownloads = s.Unique,
                EndorsementCount = s.Endorse,
                ViewCount = s.Downloads * 3,
                PublishedAtUtc = DateTimeOffset.UtcNow.AddDays(-Random.Shared.Next(3, 60)),
                RedistributionPolicy = RedistributionPermission.WithCredit
            };

            mod.Authors.Add(new ModAuthor { UserId = author.Id, IsPrimaryOwner = true });
            foreach (var tag in s.Tags)
            {
                mod.Tags.Add(new ModTag { Slug = tag });
            }

            foreach (var ver in game.Versions)
            {
                mod.CompatibleVersions.Add(new ModGameVersion { VersionLabel = ver.VersionLabel });
            }

            var storageKey = $"seed/{game.Slug}/{s.Slug}.zip";
            var compatLabel = string.Join(", ", game.Versions.Select(v => v.VersionLabel));
            var archiveBytes = SeedModArchiveBuilder.BuildArchiveBytes(
                game.Slug,
                s.Slug,
                s.Title,
                s.Version,
                author.DisplayName,
                category.Slug,
                compatLabel,
                "İlk kararlı ana mod paketi.",
                "Arşiv içeriğini oyun kök/Data dizinine çıkarın.");
            await using var ms = new MemoryStream(archiveBytes);
            var stored = await storage.SaveAsync(storageKey, ms, "application/zip", ct);

            mod.Files.Add(new ModFile
            {
                DisplayName = $"{s.Title} (Ana Dosya)",
                FileName = $"{s.Slug}-{s.Version}.zip",
                Version = s.Version,
                Category = ModFileCategory.Main,
                Description = "Tam sürüm kurulum arşivi.",
                Changelog = "En güncel ana paket.",
                StorageKey = stored.StorageKey,
                FileSizeBytes = stored.SizeBytes,
                Sha256Hex = stored.Sha256Hex,
                ScanStatus = FileScanStatus.Clean,
                DownloadCount = s.Downloads,
                UniqueDownloadCount = s.Unique,
                IsPrimary = true,
                IsActive = true
            });

            if (s.Slug == "aurora-weather-redux")
            {
                mod.Dependencies.Add(new ModDependency
                {
                    ExternalName = "Script Extender (SKSE64)",
                    ExternalUrl = "https://skse.silverlock.org",
                    Type = DependencyType.Required,
                    Notes = "v2.2.6 veya üzeri gereklidir."
                });
                mod.Conflicts.Add(new ModConflict
                {
                    ExternalName = "Legacy Fog Overhaul",
                    Reason = "İç mekân sis tablolarını çakıştırır."
                });
            }

            db.Mods.Add(mod);
            addedAny = true;
        }

        if (addedAny)
        {
            await db.SaveChangesAsync(ct);
        }

        return await db.Mods
            .Include(m => m.Files)
            .OrderBy(m => m.GameSlug)
            .ThenBy(m => m.Slug)
            .ToListAsync(ct);
    }

    private static async Task EnsurePaidPricingAsync(ModsDbContext modsDb, CancellationToken ct)
    {
        var targetSlugs = ExistingPaidModPrices.Keys.ToArray();
        var mods = await modsDb.Mods
            .Where(m => targetSlugs.Contains(m.Slug))
            .ToListAsync(ct);

        var updated = false;
        foreach (var mod in mods)
        {
            var expectedPrice = ExistingPaidModPrices[mod.Slug];
            if (!mod.IsPaid || mod.PriceCents != expectedPrice)
            {
                mod.IsPaid = true;
                mod.PriceCents = expectedPrice;
                updated = true;
            }
        }

        if (updated)
        {
            await modsDb.SaveChangesAsync(ct);
        }
    }

    private static async Task SeedCommunityAndCollectionsAsync(
        CommunityDbContext communityDb,
        CollectionsDbContext collectionsDb,
        ForumDbContext forumDb,
        List<Game> games,
        List<Mod> mods,
        ApplicationUser author,
        CancellationToken ct)
    {
        var firstMod = mods.FirstOrDefault(m => m.Slug == "aurora-weather-redux") ?? mods.FirstOrDefault();
        var secondMod = mods.FirstOrDefault(m => m.Slug == "nordic-ui-clean") ?? mods.Skip(1).FirstOrDefault();
        if (firstMod is null || secondMod is null)
        {
            return;
        }

        if (!await communityDb.Comments.AnyAsync(c => c.ModId == firstMod.Id && c.IsAuthorBadge, ct))
        {
            communityDb.Comments.Add(new ModComment
            {
                ModId = firstMod.Id,
                UserId = author.Id,
                AuthorNameSnapshot = author.DisplayName,
                Body = "Hoş geldiniz! Kurulum veya yükleme sırası sorularınızı buradan paylaşabilirsiniz.",
                IsPinned = true,
                IsAuthorBadge = true
            });
            await communityDb.SaveChangesAsync(ct);
        }

        if (!await communityDb.BugReports.AnyAsync(b => b.ModId == firstMod.Id, ct))
        {
            communityDb.BugReports.Add(new BugReport
            {
                ModId = firstMod.Id,
                ReporterUserId = author.Id,
                ReporterNameSnapshot = author.DisplayName,
                Title = "Gece yarısı kar fırtınasında hafif parlaklık",
                Description = "1.6.1170 sürümünde ENB açıkken kontrol ediliyor.",
                GameVersion = "1.6.1170",
                ModVersion = firstMod.CurrentVersion,
                Status = BugStatus.Investigating
            });
            await communityDb.SaveChangesAsync(ct);
        }

        var skyrim = games.FirstOrDefault(g => g.Slug == "skyrim-se") ?? games[0];
        if (!await collectionsDb.Collections.AnyAsync(c => c.Slug == "skyrim-essentials-2026", ct))
        {
            var collection = new ModCollection
            {
                GameId = skyrim.Id,
                GameSlug = skyrim.Slug,
                Slug = "skyrim-essentials-2026",
                Title = "Skyrim Temel İyileştirme Koleksiyonu",
                Summary = "Performansı bozmadan ışıklandırma ve modern arayüz sunan kürasyonlu başlangıç paketi.",
                CuratorUserId = author.Id,
                CuratorNameSnapshot = author.DisplayName,
                LatestRevisionNumber = 1,
                DownloadCount = 4820
            };
            var rev = new CollectionRevision { CollectionId = collection.Id, RevisionNumber = 1, GameVersion = "1.6.1170", Changelog = "İlk sürüm" };
            var firstFile = firstMod.Files.FirstOrDefault();
            var secondFile = secondMod.Files.FirstOrDefault();
            if (firstFile is not null)
            {
                rev.Items.Add(new CollectionItem
                {
                    ModId = firstMod.Id,
                    ModFileId = firstFile.Id,
                    ModTitleSnapshot = firstMod.Title,
                    PinnedVersion = firstMod.CurrentVersion,
                    IsRequired = true,
                    LoadOrder = 1,
                    InstallNotes = "Önce ışıklandırma paketini kurun."
                });
            }

            if (secondFile is not null)
            {
                rev.Items.Add(new CollectionItem
                {
                    ModId = secondMod.Id,
                    ModFileId = secondFile.Id,
                    ModTitleSnapshot = secondMod.Title,
                    PinnedVersion = secondMod.CurrentVersion,
                    IsRequired = false,
                    LoadOrder = 2,
                    InstallNotes = "Opsiyonel modern arayüz."
                });
            }

            collection.Revisions.Add(rev);
            collectionsDb.Collections.Add(collection);
            await collectionsDb.SaveChangesAsync(ct);
        }

        var generalCategory = await forumDb.Categories.FirstOrDefaultAsync(c => c.Slug == "general", ct);
        if (generalCategory is not null && !await forumDb.Topics.AnyAsync(ct))
        {
            forumDb.Topics.Add(new ForumTopic
            {
                CategoryId = generalCategory.Id,
                Slug = "welcome-to-modforge",
                Title = "ModForge Topluluğuna Hoş Geldiniz!",
                Body = "Tüm oyunlar için mod keşfi, koleksiyonlar, Bug Tracker ve nxm:// entegrasyonu aktif.",
                AuthorUserId = author.Id,
                AuthorNameSnapshot = author.DisplayName,
                IsPinned = true,
                ReplyCount = 0
            });
            await forumDb.SaveChangesAsync(ct);
        }
    }

    private static async Task SeedPromoCodesAndModPacksAsync(
        MonetizationDbContext monetizationDb,
        ModsDbContext modsDb,
        ApplicationUser author,
        CancellationToken ct)
    {
        var promoSpecs = new[]
        {
            new PromoCode { Code = "MOD10", DiscountPercent = 10, MaxUses = 500, UsedCount = 0, IsActive = true },
            new PromoCode { Code = "HOSGELDIN25", DiscountPercent = 25, MaxUses = 200, UsedCount = 0, IsActive = true }
        };

        var existingCodes = (await monetizationDb.PromoCodes.Select(p => p.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var promosAdded = false;
        foreach (var promo in promoSpecs)
        {
            if (existingCodes.Contains(promo.Code))
            {
                continue;
            }

            monetizationDb.PromoCodes.Add(promo);
            promosAdded = true;
        }

        if (promosAdded)
        {
            await monetizationDb.SaveChangesAsync(ct);
        }

        var modsBySlug = await modsDb.Mods.AsNoTracking()
            .ToDictionaryAsync(m => m.Slug, StringComparer.OrdinalIgnoreCase, ct);

        var packSpecs = new (string Slug, string Title, string Desc, string GameSlug, int DiscountPercent, long PriceCents, string[] ModSlugs)[]
        {
            (
                "creator-premium-essentials",
                "Creator Premium Koleksiyon Paketi",
                "Hyperion Cyberware, Astralmancer ve Kaer Morhen 4K dokularını %20 indirimle içeren seçkin paket.",
                "cyberpunk-2077",
                20,
                1438,
                ["hyperion-cyberware-pack", "astralmancer-class", "kaer-morhen-4k-textures"]
            ),
            (
                "minecraft-ultimate-bundle",
                "Minecraft Ultimate Overhaul Paketi",
                "Ultra Realism Overhaul ve Expanded Combat AI modlarını tek siparişte edinin.",
                "minecraft",
                15,
                1103,
                ["minecraft-ultra-realism-overhaul", "minecraft-expanded-combat-ai"]
            ),
            (
                "tactical-combat-bundle",
                "Taktiksel Savaş AI Paketi",
                "Bannerlord ve Fallout 4 genişletilmiş savaş yapay zekâsı modlarının indirimli paketi.",
                "bannerlord",
                15,
                848,
                ["bannerlord-expanded-combat-ai", "fallout-4-expanded-combat-ai"]
            )
        };

        var existingPackSlugs = (await monetizationDb.ModPacks.Select(p => p.Slug).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var packsAdded = false;
        foreach (var spec in packSpecs)
        {
            if (existingPackSlugs.Contains(spec.Slug))
            {
                continue;
            }

            var includedMods = spec.ModSlugs
                .Where(modsBySlug.ContainsKey)
                .Select(slug => modsBySlug[slug])
                .ToList();
            if (includedMods.Count == 0)
            {
                continue;
            }

            var pack = new ModPack
            {
                CreatorUserId = author.Id,
                Slug = spec.Slug,
                Title = spec.Title,
                Description = spec.Desc,
                ThumbnailUrl = includedMods[0].ThumbnailUrl,
                GameSlug = spec.GameSlug,
                DiscountPercent = spec.DiscountPercent,
                PriceCents = spec.PriceCents,
                IsPublished = true
            };

            foreach (var mod in includedMods)
            {
                pack.Items.Add(new ModPackItem { ModId = mod.Id });
            }

            monetizationDb.ModPacks.Add(pack);
            packsAdded = true;
        }

        if (packsAdded)
        {
            await monetizationDb.SaveChangesAsync(ct);
        }
    }

    private static async Task BackfillSeedImagesAsync(
        GamesDbContext gamesDb,
        ModsDbContext modsDb,
        CancellationToken ct)
    {
        var updatedGames = false;
        var games = await gamesDb.Games.ToListAsync(ct);
        foreach (var game in games)
        {
            var expectedUrl = $"/images/games/{game.Slug}.jpg";
            if (string.IsNullOrWhiteSpace(game.CoverImageUrl) || !string.Equals(game.CoverImageUrl, expectedUrl, StringComparison.OrdinalIgnoreCase))
            {
                game.CoverImageUrl = expectedUrl;
                updatedGames = true;
            }

            if (string.IsNullOrWhiteSpace(game.BannerImageUrl) || !string.Equals(game.BannerImageUrl, expectedUrl, StringComparison.OrdinalIgnoreCase))
            {
                game.BannerImageUrl = expectedUrl;
                updatedGames = true;
            }
        }

        if (updatedGames)
        {
            await gamesDb.SaveChangesAsync(ct);
        }

        var updatedMods = false;
        var mods = await modsDb.Mods.ToListAsync(ct);
        foreach (var mod in mods)
        {
            var expectedThumb = $"/images/mods/{mod.Slug}.jpg";
            if (string.IsNullOrWhiteSpace(mod.ThumbnailUrl)
                || (!mod.ThumbnailUrl.StartsWith("/images/", StringComparison.OrdinalIgnoreCase)
                    && !mod.ThumbnailUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                mod.ThumbnailUrl = expectedThumb;
                updatedMods = true;
            }
        }

        if (updatedMods)
        {
            await modsDb.SaveChangesAsync(ct);
        }
    }

    private static async Task EnsureSeedArchivePackagesRefreshedAsync(
        ModsDbContext modsDb,
        IObjectStorageService storage,
        CancellationToken ct)
    {
        const long minAuthenticArchiveBytes = 2000;
        var mods = await modsDb.Mods
            .Include(m => m.Files)
            .Include(m => m.CompatibleVersions)
            .ToListAsync(ct);

        var updatedFiles = false;
        foreach (var mod in mods)
        {
            var compat = mod.CompatibleVersions.Count > 0
                ? string.Join(", ", mod.CompatibleVersions.Select(v => v.VersionLabel))
                : "Latest";

            foreach (var file in mod.Files)
            {
                if (!file.StorageKey.StartsWith("seed/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var exists = await storage.ExistsAsync(file.StorageKey, ct);
                if (exists && file.FileSizeBytes >= minAuthenticArchiveBytes)
                {
                    continue;
                }

                var archiveBytes = SeedModArchiveBuilder.BuildArchiveBytes(
                    mod.GameSlug,
                    mod.Slug,
                    mod.Title,
                    file.Version,
                    mod.AuthorNameSnapshot,
                    file.Category.ToString(),
                    compat,
                    file.Changelog ?? "Güncel mod sürümü.",
                    mod.InstallInstructions ?? "Arşiv içeriğini oyunun mod dizinine çıkarın.");

                await using var ms = new MemoryStream(archiveBytes);
                var stored = await storage.SaveAsync(file.StorageKey, ms, "application/zip", ct);
                file.FileSizeBytes = stored.SizeBytes;
                file.Sha256Hex = stored.Sha256Hex;
                updatedFiles = true;
            }
        }

        if (updatedFiles)
        {
            await modsDb.SaveChangesAsync(ct);
        }
    }

    private static async Task BackfillModVersionsAndCommentsAsync(
        ModsDbContext modsDb,
        CommunityDbContext communityDb,
        IObjectStorageService storage,
        CancellationToken ct)
    {
        var mods = await modsDb.Mods
            .Include(m => m.Files)
            .ToListAsync(ct);

        if (mods.Count == 0)
        {
            return;
        }

        var filesAdded = false;
        foreach (var mod in mods)
        {
            if (RealModsCatalogSeeder.RealModSlugs.Contains(mod.Slug))
            {
                continue;
            }

            var activeFilesCount = mod.Files.Count(f => f.IsActive && !f.IsDeleted);
            if (activeFilesCount >= TargetFileVersionsPerMod)
            {
                continue;
            }

            var knownVersions = mod.Files
                .Select(f => f.Version)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var extraSpecs = BuildAdditionalVersionSpecs(mod.Title, mod.CurrentVersion);
            foreach (var spec in extraSpecs)
            {
                if (activeFilesCount >= TargetFileVersionsPerMod)
                {
                    break;
                }

                if (knownVersions.Contains(spec.Version))
                {
                    continue;
                }

                var storageKey = $"seed/{mod.GameSlug}/{mod.Slug}-{spec.FileSuffix}.zip";
                var archiveBytes = SeedModArchiveBuilder.BuildArchiveBytes(
                    mod.GameSlug,
                    mod.Slug,
                    mod.Title,
                    spec.Version,
                    mod.AuthorNameSnapshot,
                    spec.Category.ToString(),
                    "Latest",
                    spec.Changelog,
                    mod.InstallInstructions ?? "Arşiv içeriğini oyunun mod dizinine çıkarın.");
                await using var ms = new MemoryStream(archiveBytes);
                var stored = await storage.SaveAsync(storageKey, ms, "application/zip", ct);

                modsDb.ModFiles.Add(new ModFile
                {
                    ModId = mod.Id,
                    DisplayName = spec.DisplayName,
                    FileName = $"{mod.Slug}-{spec.FileSuffix}.zip",
                    Version = spec.Version,
                    Category = spec.Category,
                    Description = spec.Description,
                    Changelog = spec.Changelog,
                    StorageKey = stored.StorageKey,
                    FileSizeBytes = stored.SizeBytes,
                    Sha256Hex = stored.Sha256Hex,
                    ScanStatus = FileScanStatus.Clean,
                    DownloadCount = Math.Max(120, mod.TotalDownloads / spec.DownloadDivisor),
                    UniqueDownloadCount = Math.Max(80, mod.UniqueDownloads / spec.DownloadDivisor),
                    IsPrimary = false,
                    IsActive = true
                });
                knownVersions.Add(spec.Version);
                activeFilesCount++;
                filesAdded = true;
            }
        }

        if (filesAdded)
        {
            await modsDb.SaveChangesAsync(ct);
        }

        var modIds = mods.Select(m => m.Id).ToArray();
        var existingComments = await communityDb.Comments
            .Where(c => modIds.Contains(c.ModId) && !c.IsAuthorBadge && c.ParentCommentId == null)
            .ToListAsync(ct);

        var commentsDirty = false;
        var commentsByMod = existingComments.GroupBy(c => c.ModId).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var mod in mods)
        {
            var reviews = BuildMixedReviewComments(mod.Title);
            var modComments = commentsByMod.TryGetValue(mod.Id, out var list) ? list : [];

            for (var i = 0; i < modComments.Count; i++)
            {
                if (!modComments[i].Rating.HasValue)
                {
                    modComments[i].Rating = modComments[i].Body.Contains("[Olumsuz]", StringComparison.OrdinalIgnoreCase)
                        ? reviews[i % reviews.Count].Rating <= 3 ? reviews[i % reviews.Count].Rating : 2
                        : reviews[i % reviews.Count].Rating;
                    commentsDirty = true;
                }
            }

            if (modComments.Count < TargetReviewCommentsPerMod)
            {
                foreach (var review in reviews.Skip(modComments.Count).Take(TargetReviewCommentsPerMod - modComments.Count))
                {
                    communityDb.Comments.Add(new ModComment
                    {
                        ModId = mod.Id,
                        UserId = Guid.NewGuid(),
                        AuthorNameSnapshot = review.AuthorName,
                        Body = review.Body,
                        Rating = review.Rating,
                        IsPinned = false,
                        IsLocked = false,
                        IsAuthorBadge = false
                    });
                    commentsDirty = true;
                }
            }
        }

        if (commentsDirty)
        {
            await communityDb.SaveChangesAsync(ct);
        }

        var allRatings = await communityDb.Comments
            .AsNoTracking()
            .Where(c => modIds.Contains(c.ModId) && c.ParentCommentId == null && c.Rating != null)
            .Select(c => new { c.ModId, Rating = c.Rating!.Value })
            .ToListAsync(ct);

        var ratingsLookup = allRatings
            .GroupBy(r => r.ModId)
            .ToDictionary(g => g.Key, g => (Avg: Math.Round(g.Average(x => (double)x.Rating), 1), Count: g.Count()));

        var ratingsUpdated = false;
        foreach (var mod in mods)
        {
            if (ratingsLookup.TryGetValue(mod.Id, out var summary)
                && (Math.Abs(mod.AverageRating - summary.Avg) > 0.001 || mod.ReviewCount != summary.Count))
            {
                mod.AverageRating = summary.Avg;
                mod.ReviewCount = summary.Count;
                ratingsUpdated = true;
            }
        }

        if (ratingsUpdated)
        {
            await modsDb.SaveChangesAsync(ct);
        }
    }

    private sealed record SeedFileVersionSpec(
        string DisplayName,
        string FileSuffix,
        string Version,
        ModFileCategory Category,
        string Description,
        string Changelog,
        int DownloadDivisor);

    private static IReadOnlyList<SeedFileVersionSpec> BuildAdditionalVersionSpecs(
        string title,
        string currentVersion) =>
    [
        new(
            $"{title} — Hotfix Güncellemesi",
            $"{currentVersion}-hotfix1",
            $"{currentVersion}-hotfix1",
            ModFileCategory.Update,
            "Küçük çökme ve metin hizalama sorunlarını çözen hızlı yama. Önce ana dosyayı kurun.",
            "Hafif bellek sızıntısı ve nadir menü donma hatası giderildi.",
            3),
        new(
            $"{title} — Lite Performans Paketi",
            $"{currentVersion}-lite",
            $"{currentVersion}-lite",
            ModFileCategory.Optional,
            "Düşük VRAM ve dizüstü sistemler için optimize edilmiş hafif doku/ayar sürümü.",
            "Orta segment ekran kartları için FPS +%12 iyileştirme sağlandı.",
            4),
        new(
            $"{title} — Topluluk Uyumluluk Yaması",
            $"{currentVersion}-compat",
            $"{currentVersion}-compat",
            ModFileCategory.Miscellaneous,
            "Popüler arayüz ve hava/denge modlarıyla birlikte sorunsuz çalışmak için uyumluluk dosyası.",
            "Çakışan kaynak anahtarları ayrıştırıldı, yükleme sırası notları eklendi.",
            5),
        new(
            $"{title} — Önceki Kararlı Sürüm",
            "v1.3.0-legacy",
            "1.3.0",
            ModFileCategory.Old,
            "Eski oyun yamaları ve mevcut kayıt dosyaları için arşivlenmiş kararlı sürüm.",
            "Dengeleme revizyonları ve ilk performans geçişi.",
            6),
        new(
            $"{title} — İlk Yayın Arşivi",
            "v1.0.0-initial",
            "1.0.0",
            ModFileCategory.Old,
            "Modun ilk çıkış sürümü (yalnızca arşiv ve uyumluluk testi amaçlı).",
            "Temel özelliklerin ilk topluluk sürümü.",
            10)
    ];

    private sealed record SeedCommentSpec(string AuthorName, string Body, int Rating);

    private static IReadOnlyList<SeedCommentSpec> BuildMixedReviewComments(string modTitle) =>
    [
        new("EmreK", $"[Olumlu] {modTitle} gerçekten harika olmuş. Kurulum sorunsuz geçti, FPS düşüşü neredeyse hiç yaşamadım.", 5),
        new("Zeynep_TR", $"[Olumlu] Aylardır aradığım kalite! {modTitle} oyunun atmosferini bambaşka bir seviyeye taşımış, elinize sağlık.", 5),
        new("Burak_Mod", $"[Olumsuz] Son oyun güncellemesinden sonra {modTitle} bazı sahnelerde hafif takılma yapıyor. Hotfix sürümünü deneyeceğim.", 2),
        new("MertOyuncu", $"[Olumlu] nxm:// ile tek tıkla kurdum ve 20 saattir tek bir çökme bile görmedim. Kesinlikle öneriyorum.", 5),
        new("CanerB", $"[Olumsuz] Başka bir arayüz/grafik moduyla yükleme sırasında çakışma yaşadım, uyumluluk yaması şart oldu.", 2),
        new("SedaN", $"[Olumlu] Lite sürümü dizüstü bilgisayarımda mükemmel çalıştı. Detayları koruyup performansı kurtarmışsınız.", 4),
        new("KaanT", $"[Olumsuz] Kurulum rehberi biraz kısa kalmış; yeni başlayanlar için bağımlılık sırası daha açık yazılabilir.", 3),
        new("DenizV", $"[Olumlu] Changelog düzenli tutuluyor ve eski sürümlerin hâlâ indirilebilir olması kayıt dosyalarımı kurtardı.", 5),
        new("OguzhanD", $"[Olumsuz] Renk/denge ayarı herkese hitap etmeyebilir, benim gözüme biraz keskin geldi. Opsiyonel ayar dosyası güzel olurdu.", 2),
        new("ElifG", $"[Olumlu] Genel olarak çok başarılı bir çalışma, Bug Tracker üzerinden bildirilen hatalara hızlı dönülmesi güven veriyor.", 4)
    ];
}
