using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Community;
using ModForge.Modules.Games.Domain;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Mods.Domain;
using ModForge.Modules.Mods.Infrastructure;
using ModForge.Platform.Storage;
using ModForge.SharedKernel.Constants;

namespace ModForge.Host.Api.Infrastructure;

public static class RealModsCatalogSeeder
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true
    };

    public static IReadOnlySet<string> RealModSlugs { get; } = BuildSpecs()
        .Select(s => s.Slug)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private sealed record RealVersionSpec(
        string DisplayName,
        string Version,
        string GameVersionCompatibility,
        ModFileCategory Category,
        string FileSlugSuffix,
        string Description,
        string Changelog,
        bool IsPrimary,
        int DownloadDivisor);

    private sealed record RealDependencySpec(
        string? TargetModSlug,
        string ExternalName,
        string ExternalUrl,
        DependencyType Type,
        string Notes);

    private sealed record RealConflictSpec(
        string ExternalName,
        string Reason);

    private sealed record RealModSpec(
        string GameSlug,
        string PreferredCategorySlug,
        string Slug,
        string Title,
        string AuthorCredit,
        string OfficialUrl,
        string SourcePlatform,
        string Summary,
        string Highlights,
        string InstallInstructions,
        long Downloads,
        long Unique,
        long Endorse,
        string[] Tags,
        string[] CompatibleGameVersions,
        RealVersionSpec[] Versions,
        RealDependencySpec[] Dependencies,
        RealConflictSpec[] Conflicts);

    public static async Task EnsureRealModsSeededAsync(
        ModsDbContext modsDb,
        CommunityDbContext communityDb,
        IObjectStorageService storage,
        List<Game> games,
        ApplicationUser seedOwner,
        CancellationToken cancellationToken = default)
    {
        var specs = BuildSpecs();
        var gameBySlug = games.ToDictionary(g => g.Slug, StringComparer.OrdinalIgnoreCase);

        var existingMods = await modsDb.Mods.IgnoreQueryFilters()
            .Include(m => m.Files)
            .Include(m => m.Dependencies)
            .ToListAsync(cancellationToken);

        var existingByKey = existingMods
            .ToDictionary(m => $"{m.GameSlug}:{m.Slug}", StringComparer.OrdinalIgnoreCase);

        var modsBySlug = existingMods
            .GroupBy(m => m.Slug, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var modsAdded = false;
        var createdMods = new List<(Mod Mod, RealModSpec Spec)>();

        foreach (var spec in specs)
        {
            var key = $"{spec.GameSlug}:{spec.Slug}";
            if (existingByKey.TryGetValue(key, out var existing))
            {
                modsBySlug[spec.Slug] = existing;
                continue;
            }

            if (!gameBySlug.TryGetValue(spec.GameSlug, out var game))
            {
                continue;
            }

            var category = game.Categories.FirstOrDefault(c =>
                string.Equals(c.Slug, spec.PreferredCategorySlug, StringComparison.OrdinalIgnoreCase))
                ?? game.Categories.FirstOrDefault();

            if (category is null)
            {
                continue;
            }

            var primaryVersion = spec.Versions.FirstOrDefault(v => v.IsPrimary) ?? spec.Versions[0];

            var descriptionMarkdown = $"""
                {spec.Summary}

                > **Referans Kayıt Notu:** Bu kayıt **ModForge** kataloğunda gerçek topluluk modunun metadatasını, sürüm geçmişini ve kurulum rehberini sunar. Telif haklarına saygı gereği üçüncü taraf çalıştırılabilir ikili dosyalar (DLL/EXE) yeniden dağıtılmaz; indirilebilir `.zip` paketleri sürüm manifestosu, kurulum adımları ve resmi indirme bağlantılarını içerir.

                - **Orijinal Geliştirici:** {spec.AuthorCredit}
                - **Resmi Kaynak ({spec.SourcePlatform}):** [{spec.OfficialUrl}]({spec.OfficialUrl})
                - **Güncel Sürüm:** `{primaryVersion.Version}`

                ### Öne Çıkan Özellikler
                {spec.Highlights}
                """;

            var changelogBuilder = new StringBuilder();
            foreach (var ver in spec.Versions)
            {
                changelogBuilder.AppendLine($"### {ver.Version} ({ver.GameVersionCompatibility})");
                changelogBuilder.AppendLine($"- {ver.Changelog}");
                changelogBuilder.AppendLine();
            }

            var mod = new Mod
            {
                GameId = game.Id,
                GameSlug = game.Slug,
                CategoryId = category.Id,
                Slug = spec.Slug,
                Title = spec.Title,
                Summary = spec.Summary,
                DescriptionMarkdown = descriptionMarkdown.Trim(),
                ChangelogMarkdown = changelogBuilder.ToString().Trim(),
                InstallInstructions = $"{spec.InstallInstructions}\nResmi indirme sayfası: {spec.OfficialUrl}",
                ThumbnailUrl = $"/images/mods/{spec.Slug}.jpg",
                PrimaryAuthorId = seedOwner.Id,
                AuthorNameSnapshot = spec.AuthorCredit,
                CurrentVersion = primaryVersion.Version,
                Status = ModStatus.Published,
                IsAdultContent = false,
                IsPaid = false,
                PriceCents = 0,
                TotalDownloads = spec.Downloads,
                UniqueDownloads = spec.Unique,
                EndorsementCount = spec.Endorse,
                ViewCount = spec.Downloads * 4,
                PublishedAtUtc = DateTimeOffset.UtcNow.AddDays(-Random.Shared.Next(5, 90)),
                RedistributionPolicy = RedistributionPermission.AskAuthor,
                PermissionsNote = $"Orijinal haklar {spec.AuthorCredit} geliştiricisine aittir. Güncel ikili dosyalar için {spec.SourcePlatform} sayfasını ziyaret edin."
            };

            mod.Authors.Add(new ModAuthor { UserId = seedOwner.Id, IsPrimaryOwner = true });
            foreach (var tag in spec.Tags)
            {
                mod.Tags.Add(new ModTag { Slug = tag });
            }

            foreach (var gameVersion in spec.CompatibleGameVersions)
            {
                mod.CompatibleVersions.Add(new ModGameVersion { VersionLabel = gameVersion });
            }

            foreach (var ver in spec.Versions)
            {
                var safeFileName = $"{spec.Slug}-{ver.FileSlugSuffix}.zip";
                var storageKey = $"seed/real/{game.Slug}/{safeFileName}";
                var archiveBytes = CreateReferenceZipArchive(spec, ver);
                await using var ms = new MemoryStream(archiveBytes);
                var stored = await storage.SaveAsync(storageKey, ms, "application/zip", cancellationToken);

                mod.Files.Add(new ModFile
                {
                    DisplayName = ver.DisplayName,
                    FileName = safeFileName,
                    Version = ver.Version,
                    Category = ver.Category,
                    Description = $"{ver.Description} (Uyumluluk: {ver.GameVersionCompatibility})",
                    Changelog = ver.Changelog,
                    StorageKey = stored.StorageKey,
                    FileSizeBytes = stored.SizeBytes,
                    Sha256Hex = stored.Sha256Hex,
                    ScanStatus = FileScanStatus.Clean,
                    DownloadCount = Math.Max(450, spec.Downloads / ver.DownloadDivisor),
                    UniqueDownloadCount = Math.Max(280, spec.Unique / ver.DownloadDivisor),
                    IsPrimary = ver.IsPrimary,
                    IsActive = true
                });
            }

            foreach (var conflict in spec.Conflicts)
            {
                mod.Conflicts.Add(new ModConflict
                {
                    ExternalName = conflict.ExternalName,
                    Reason = conflict.Reason
                });
            }

            modsDb.Mods.Add(mod);
            existingByKey[key] = mod;
            modsBySlug[spec.Slug] = mod;
            createdMods.Add((mod, spec));
            modsAdded = true;
        }

        if (modsAdded)
        {
            await modsDb.SaveChangesAsync(cancellationToken);
        }

        // Link internal RequiredModId dependencies once all real mod records exist.
        var depsAdded = false;
        foreach (var spec in specs)
        {
            if (spec.Dependencies.Length == 0 || !modsBySlug.TryGetValue(spec.Slug, out var mod))
            {
                continue;
            }

            var existingDepNames = mod.Dependencies
                .Select(d => d.ExternalName ?? string.Empty)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var dep in spec.Dependencies)
            {
                if (existingDepNames.Contains(dep.ExternalName))
                {
                    continue;
                }

                Guid? targetId = null;
                if (!string.IsNullOrWhiteSpace(dep.TargetModSlug) && modsBySlug.TryGetValue(dep.TargetModSlug, out var targetMod))
                {
                    targetId = targetMod.Id;
                }

                modsDb.ModDependencies.Add(new ModDependency
                {
                    ModId = mod.Id,
                    RequiredModId = targetId,
                    ExternalName = dep.ExternalName,
                    ExternalUrl = dep.ExternalUrl,
                    Type = dep.Type,
                    Notes = dep.Notes
                });
                depsAdded = true;
            }
        }

        if (depsAdded)
        {
            await modsDb.SaveChangesAsync(cancellationToken);
        }

        // Seed curated community comments + star ratings for newly added real mods.
        if (createdMods.Count > 0)
        {
            var realModIds = createdMods.Select(x => x.Mod.Id).ToArray();
            var existingCommentModIds = (await communityDb.Comments
                .AsNoTracking()
                .Where(c => realModIds.Contains(c.ModId) && c.ParentCommentId == null)
                .Select(c => c.ModId)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet();

            var commentsDirty = false;
            foreach (var (mod, spec) in createdMods)
            {
                if (existingCommentModIds.Contains(mod.Id))
                {
                    continue;
                }

                var reviews = BuildRealModReviews(spec.Title, spec.CompatibleGameVersions[0]);
                foreach (var review in reviews)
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

            if (commentsDirty)
            {
                await communityDb.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private static byte[] CreateReferenceZipArchive(RealModSpec spec, RealVersionSpec version)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = new
            {
                schemaVersion = "1.0",
                gameSlug = spec.GameSlug,
                modSlug = spec.Slug,
                title = spec.Title,
                authorCredit = spec.AuthorCredit,
                sourcePlatform = spec.SourcePlatform,
                officialUrl = spec.OfficialUrl,
                version = version.Version,
                category = version.Category.ToString(),
                gameVersionCompatibility = version.GameVersionCompatibility,
                packageKind = "metadata-reference-archive",
                redistributesThirdPartyBinaries = false
            };

            WriteZipEntry(zip, "meta/manifest.json", JsonSerializer.Serialize(manifest, ManifestJsonOptions));
            WriteZipEntry(zip, "docs/README.txt", $"""
                {spec.Title} — v{version.Version}
                Gelistirici: {spec.AuthorCredit}
                Oyun: {spec.GameSlug} (Uyumluluk: {version.GameVersionCompatibility})
                Resmi Kaynak ({spec.SourcePlatform}): {spec.OfficialUrl}

                NOT: Bu arsiv ModForge referans paketidir. Calistirilabilir ucuncu taraf ikili dosyalar
                telif haklari nedeniyle icerilmez. Resmi surum paketini yukaridaki baglantidan indirin.
                """);
            WriteZipEntry(zip, "docs/INSTALL.txt", $"""
                Kurulum Rehberi — {spec.Title} v{version.Version}
                --------------------------------------------------
                {spec.InstallInstructions}

                Hedef Oyun Surumu: {version.GameVersionCompatibility}
                Resmi Indirme: {spec.OfficialUrl}
                """);
            WriteZipEntry(zip, "docs/CHANGELOG.md", $"""
                # {spec.Title} — Changelog ({version.Version})

                - Uyumlu oyun surumu: {version.GameVersionCompatibility}
                - Degisiklik ozeti: {version.Changelog}
                - Kaynak: {spec.OfficialUrl}
                """);
            WriteZipEntry(zip, "config/modforge-reference.ini", $"""
                [ModForgeReference]
                Game={spec.GameSlug}
                ModSlug={spec.Slug}
                Version={version.Version}
                OfficialUrl={spec.OfficialUrl}
                CompatibleGameVersion={version.GameVersionCompatibility}
                """);
        }

        return memory.ToArray();
    }

    private static void WriteZipEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private sealed record ReviewSeed(string AuthorName, string Body, int Rating);

    private static IReadOnlyList<ReviewSeed> BuildRealModReviews(string title, string gameVersion) =>
    [
        new("KeremY", $"[Olumlu] {title} olmadan {gameVersion} kurulumu düşünülemez. Her yeni yamada sürüm geçmişi çok işe yarıyor.", 5),
        new("MelisA", $"[Olumlu] Resmi indirme bağlantısı ve sürüm uyumluluk notları çok temiz hazırlanmış, yanlış sürüm kurmaktan kurtuldum.", 5),
        new("Tolga_Dev", $"[Olumsuz] Oyun güncellendiğinde eski {title} sürümü açılışta uyarı veriyor; sürüm eşleştirmesine dikkat etmek şart.", 2),
        new("DenizK", $"[Olumlu] Kurulum rehberindeki adımları takip edince ilk seferde sorunsuz çalıştı.", 5),
        new("OnurB", $"[Olumsuz] Yeni başlayanlar için bağımlılık sırası ilk bakışta karmaşık gelebilir, görsel rehber faydalı olur.", 3),
        new("EceS", $"[Olumlu] Farklı oyun sürümleri için arşiv kayıtlarının tek sayfada durması mükemmel.", 4),
        new("BarisM", $"[Olumsuz] Yanlış oyun yamasıyla eşleştirince diğer script modlarıyla çakışma yaşanabiliyor.", 2),
        new("SelinT", $"[Olumlu] Topluluğun temel taşı modlardan biri. Yıllardır güncel tutulması inanılmaz.", 5),
        new("HakanR", $"[Olumlu] Referans zip içindeki manifest.json ve INSTALL.txt yapısı mod yöneticileri için gayet düzenli.", 4),
        new("CemD", $"[Olumlu] Performans etkisi sıfıra yakın, stabilite konusunda vazgeçilmez.", 5)
    ];

    private static IReadOnlyList<RealModSpec> BuildSpecs() =>
    [
        // === SKYRIM SPECIAL EDITION (4 real mods) ===
        new(
            "skyrim-se", "overhauls", "skse64",
            "SKSE64 (Skyrim Script Extender)",
            "ianpatt, behippo, purplelunchbox",
            "https://skse.silverlock.org", "Silverlock / Nexus Mods",
            "Skyrim Special Edition ve Anniversary Edition için temel komut dosyası genişleticisi.",
            "- Gelişmiş Papyrus script ve native C++ plugin desteği\n- SkyUI, Address Library ve yüzlerce modun ön koşulu\n- Her oyun çalıştırılabilir sürümüne özel arşiv geçmişi",
            "Arşiv içeriğini doğrudan SkyrimSE.exe dosyasının bulunduğu ana oyun klasörüne çıkarın ve oyunu skse64_loader.exe ile başlatın.",
            28400000, 14200000, 482000,
            ["lore-friendly", "performance", "immersion"],
            ["1.7.104", "1.6.1170", "1.6.1130", "1.6.640", "1.5.97"],
            [
                new("SKSE64 2.3.1 (AE 1.7.104)", "2.3.1", "Skyrim 1.7.104", ModFileCategory.Main, "2.3.1-ae17104", "Güncel Skyrim AE 1.7.104 sürümü için ana loader paketi.", "1.7.104 adres eşlemeleri ve loader kararlılık güncellemesi.", true, 1),
                new("SKSE64 2.2.6 (AE 1.6.1170)", "2.2.6", "Skyrim 1.6.1170 / 1.6.1179", ModFileCategory.Old, "2.2.6-ae161170", "1.6.1170 sürümüne sabitlenmiş oyuncular için kararlı arşiv.", "Steam ve GOG 1.6.1170/1.6.1179 uyumluluk paketi.", false, 2),
                new("SKSE64 2.2.5 (AE 1.6.1130)", "2.2.5", "Skyrim 1.6.1130", ModFileCategory.Old, "2.2.5-ae161130", "1.6.1130 sürümü için arşivlenmiş yapı.", "Creations güncellemesi sonrası ilk uyumluluk düzeltmesi.", false, 4),
                new("SKSE64 2.2.3 (AE 1.6.640)", "2.2.3", "Skyrim 1.6.640", ModFileCategory.Old, "2.2.3-ae16640", "Yaygın mod listelerinin kullandığı 1.6.640 sürümü.", "1.6.640 runtime desteği ve DLL yükleyici iyileştirmesi.", false, 3),
                new("SKSE64 2.0.20 (SE 1.5.97 Legacy)", "2.0.20", "Skyrim SE 1.5.97", ModFileCategory.Old, "2.0.20-se1597", "Klasik Special Edition 1.5.97 kurulumları için son kararlı sürüm.", "1.5.97 legacy uyumluluğu ve hata düzeltmeleri.", false, 3)
            ],
            [],
            [new("Uyumsuz Oyun Yaması", "SKSE64 yalnızca birebir eşleşen SkyrimSE.exe sürümüyle çalışır.")]),

        new(
            "skyrim-se", "ui", "skyui-se",
            "SkyUI",
            "SkyUI Team (schlangster, Mardoxx)",
            "https://www.nexusmods.com/skyrimspecialedition/mods/12604", "Nexus Mods",
            "PC kullanıcıları için yenilenmiş envanter, büyü, takas menüleri ve Mod Configuration Menu (MCM).",
            "- Arama, kategori ve sütun sıralamalı kompakt envanter\n- Modların oyun içi ayarlarını yöneten MCM çerçevesi\n- Geniş ekran ve yüksek FPS arayüz desteği",
            "Önce oyun sürümünüzle eşleşen SKSE64 kurun, ardından SkyUI paketini mod yöneticinizle etkinleştirin.",
            36500000, 17900000, 1085000,
            ["lore-friendly", "performance"],
            ["1.7.104", "1.6.1170", "1.6.640", "1.5.97"],
            [
                new("SkyUI 5.2 SE (Ana Paket)", "5.2 SE", "Skyrim SE/AE 1.5.97 – 1.7.x", ModFileCategory.Main, "5.2-se", "Skyrim SE/AE için standart SkyUI 5.2 sürümü.", "Favoriler menüsü simge desteği ve AE uyumlu paketleme.", true, 1),
                new("SkyUI 5.2 SE — Widescreen Fix Ref", "5.2-ws", "Skyrim SE/AE (21:9 / 32:9)", ModFileCategory.Optional, "5.2-widescreen", "Ultra geniş ekranlar için ölçekleme ve hizalama notları.", "21:9 ve 32:9 çözünürlüklerde arayüz kırpılma düzeltmesi.", false, 5),
                new("SkyUI 5.1 SE (Eski Arşiv)", "5.1 SE", "Skyrim SE 1.5.x", ModFileCategory.Old, "5.1-se", "İlk Special Edition taşıması arşiv sürümü.", "MCM kararlılık ve kontrolcü navigasyon iyileştirmeleri.", false, 6)
            ],
            [new("skse64", "SKSE64 (Skyrim Script Extender)", "https://skse.silverlock.org", DependencyType.Required, "MCM ve arayüz scriptleri için SKSE64 zorunludur.")],
            [new("Eski SWF Arayüz Paketleri", "inventorymenu.swf dosyasını üzerine yazan modlar yükleme sırasına göre çakışır.")]),

        new(
            "skyrim-se", "overhauls", "ussep",
            "Unofficial Skyrim Special Edition Patch (USSEP)",
            "Arthmoor & Unofficial Patch Project Team",
            "https://www.nexusmods.com/skyrimspecialedition/mods/266", "Nexus Mods",
            "Skyrim Special Edition'daki binlerce görev, NPC, nesne ve metin hatasını gideren kapsamlı topluluk yaması.",
            "- Binlerce görev kilitlenmesi ve script hatası düzeltmesi\n- Yüzlerce mod tarafından temel gereksinim olarak kullanılır\n- Orijinal oyun dengesine sadık onarımlar",
            "Yükleme sırasında mutlaka resmi DLC dosyalarının hemen ardından, diğer tüm modlardan önce konumlandırın.",
            31200000, 15100000, 742000,
            ["lore-friendly", "immersion"],
            ["1.7.104", "1.6.1170", "1.6.640", "1.5.97"],
            [
                new("USSEP 4.3.5 (AE 1.6.1170+)", "4.3.5", "Skyrim AE 1.6.1170+", ModFileCategory.Main, "4.3.5", "Güncel Anniversary Edition görev ve yerleşim düzeltmeleri.", "DLC/Creations kaynaklı veri tabanı çakışmaları ve görev onarımları.", true, 1),
                new("USSEP 4.3.1 (AE 1.6.1130+)", "4.3.1", "Skyrim AE 1.6.1130+", ModFileCategory.Old, "4.3.1", "1.6.1130 güncelleme dönemi kararlı yama.", "ResourcePack entegrasyonu ve mesh düzeltmeleri.", false, 3),
                new("USSEP 4.2.9a (AE 1.6.640)", "4.2.9a", "Skyrim AE 1.6.640", ModFileCategory.Old, "4.2.9a", "1.6.640 sabit kurulumları için uyumlu sürüm.", "1.6.640 dönemi kritik NPC ve görev düzeltmeleri.", false, 4),
                new("USSEP 4.2.5b (SE 1.5.97 Arşiv)", "4.2.5b", "Skyrim SE 1.5.97", ModFileCategory.Old, "4.2.5b", "Klasik 1.5.97 kurulumları için arşiv referansı.", "Creations öncesi son kararlı SE sürümü.", false, 4)
            ],
            [],
            [new("Eski Yama Bağımlı Modlar", "4.3.x sonrası USSEP yalnızca 1.6.1130+ oyun sürümlerini destekler.")]),

        new(
            "skyrim-se", "overhauls", "address-library-skse",
            "Address Library for SKSE Plugins",
            "meh321",
            "https://www.nexusmods.com/skyrimspecialedition/mods/32444", "Nexus Mods",
            "SKSE C++ DLL eklentilerinin farklı Skyrim sürümlerinde yeniden derlenmeden çalışmasını sağlayan adres kütüphanesi.",
            "- AE ve SE için tek All-in-One adres veritabanı\n- Oyun yamalarından sonra eklenti uyumluluğunu kolaylaştırır\n- Neredeyse tüm modern DLL modlarının zorunlu altyapısı",
            "Mod yöneticinizle kurup Data/SKSE/Plugins dizinine yerleştirin; SKSE64 kurulu olmalıdır.",
            29800000, 14600000, 610000,
            ["performance", "lore-friendly"],
            ["1.7.104", "1.6.1170", "1.6.640", "1.5.97"],
            [
                new("All in One (AE 1.6.x / 1.7.104)", "11-aio-ae", "Skyrim 1.6.x – 1.7.104.0", ModFileCategory.Main, "aio-ae-v11", "1.6.x ve 1.7.104.0 çalıştırılabilir dosyalarını kapsayan güncel paket.", "1.7.104 adres tablosu eklendi.", true, 1),
                new("All in One (AE 1.6.1170)", "10-aio-161170", "Skyrim 1.6.1170", ModFileCategory.Old, "aio-ae-v10", "1.6.1170 ve 1.6.1179 sürüm eşlemeleri.", "1.6.1170/1179 adres tabloları doğrulandı.", false, 2),
                new("All in One (SE 1.5.97)", "2-aio-se", "Skyrim SE 1.5.97", ModFileCategory.Optional, "aio-se-v2", "Legacy 1.5.97 sürümü için adres veritabanı.", "1.5.97 sabit adres haritası.", false, 3)
            ],
            [new("skse64", "SKSE64 (Skyrim Script Extender)", "https://skse.silverlock.org", DependencyType.Required, "DLL eklentilerini yüklemek için SKSE64 gerekir.")],
            []),

        // === CYBERPUNK 2077 (3 real mods) ===
        new(
            "cyberpunk-2077", "ui", "cyber-engine-tweaks",
            "Cyber Engine Tweaks (CET)",
            "yamashi / maximegmd",
            "https://github.com/maximegmd/CyberEngineTweaks/releases", "GitHub / Nexus Mods",
            "Cyberpunk 2077 için Lua script çerçevesi, ImGui arayüz katmanı, konsol ve TweakDB düzenleyicisi.",
            "- Oyun içi komut konsolu ve mod ayar pencereleri\n- Yüzlerce oynanış ve görsel mod için Lua çalışma zamanı\n- Hafif performans ve kalite-of-life düzeltmeleri",
            "Paketi Cyberpunk 2077 ana dizinine (bin/x64/plugins/cyber_engine_tweaks) çıkarın. İlk açılışta konsol tuşunu atayın.",
            19500000, 9800000, 420000,
            ["hud", "hardcore"],
            ["2.5", "2.2", "2.13"],
            [
                new("CET v1.39.2 (Güncel)", "1.39.2", "Cyberpunk 2077 2.5 / 3.0.88+", ModFileCategory.Main, "1.39.2", "En yeni oyun güncellemesi için kararlı CET sürümü.", "Güncel patch imzaları ve Lua overlay kararlılık yaması.", true, 1),
                new("CET v1.38.0", "1.38.0", "Cyberpunk 2077 2.5", ModFileCategory.Old, "1.38.0", "2.5 geçiş sürümü için arşivlenmiş yapı.", "Overlay giriş odaklama düzeltmeleri ve yeni API kancaları.", false, 3),
                new("CET v1.35.1", "1.35.1", "Cyberpunk 2077 2.2", ModFileCategory.Old, "1.35.1", "2.2 yaması için kararlı sürüm.", "2.2 uyumluluğu ve TweakDB tarama iyileştirmeleri.", false, 2),
                new("CET v1.32.3", "1.32.3", "Cyberpunk 2077 2.13", ModFileCategory.Old, "1.32.3", "2.13 sürümünde kalan kurulumlar için arşiv.", "2.13 bellek ofset düzeltmeleri.", false, 4)
            ],
            [],
            [new("Eski version.dll Enjektörleri", "Aynı dizinde eski hook DLL'leri varsa çökme yaşanabilir.")]),

        new(
            "cyberpunk-2077", "cyberware", "red4ext",
            "RED4ext",
            "wopss",
            "https://github.com/wopss/RED4ext/releases", "GitHub / Nexus Mods",
            "REDengine 4 için native plugin ve script genişleticisi; ArchiveXL, TweakXL ve Codeware'in temel bağımlılığı.",
            "- C++ native eklenti yükleme ve SDK desteği\n- Gelişmiş thread güvenliği ve çökme günlüğü\n- Mod geliştiricileri için düşük gecikmeli hook altyapısı",
            "Paketi oyunun ana dizinine çıkarın; red4ext/logs altında başarıyla yüklendiğini doğrulayın.",
            16400000, 8600000, 315000,
            ["hardcore", "hud"],
            ["2.5", "2.2", "2.13"],
            [
                new("RED4ext v1.32.0", "1.32.0", "Cyberpunk 2077 2.5+", ModFileCategory.Main, "1.32.0", "Güncel ArchiveXL/Codeware sürümlerinin gerektirdiği ana yapı.", "Detour thread güvenliği ve nadir donma hatası çözümü.", true, 1),
                new("RED4ext v1.31.1", "1.31.1", "Cyberpunk 2077 2.21+", ModFileCategory.Old, "1.31.1", "Önceki güncel yapı arşivi.", "SDK olay dağıtıcı iyileştirmeleri.", false, 2),
                new("RED4ext v1.26.1", "1.26.1", "Cyberpunk 2077 2.2", ModFileCategory.Old, "1.26.1", "2.2 sabit kurulumları için arşiv.", "2.2 oyun motoru uyumluluk güncellemesi.", false, 3),
                new("RED4ext v1.25.0", "1.25.0", "Cyberpunk 2077 2.13", ModFileCategory.Old, "1.25.0", "2.13 yamasıyla uyumlu arşiv sürümü.", "2.13 ofset ve çökme raporu iyileştirmeleri.", false, 4)
            ],
            [],
            []),

        new(
            "cyberpunk-2077", "visuals", "archivexl",
            "ArchiveXL",
            "psiberx",
            "https://github.com/psiberx/cp2077-archive-xl/releases", "GitHub / Nexus Mods",
            "Orijinal oyun dosyalarını ezmeden özel mesh, görünüm, eşya ve yerelleştirme yüklemeyi sağlayan çerçeve.",
            "- Çakışmasız dinamik kaynak ve yerelleştirme ekleme\n- Özel kıyafet, saç ve araç modları için zorunlu çekirdek\n- Yüksek performanslı asset kayıt motoru",
            "Önce RED4ext kurun, ardından ArchiveXL arşivini Cyberpunk 2077 ana dizinine çıkarın.",
            15200000, 7900000, 294000,
            ["vehicles", "ray-tracing"],
            ["2.5", "2.2", "2.13"],
            [
                new("ArchiveXL v1.28.8", "1.28.8", "Cyberpunk 2077 2.5+ (RED4ext 1.32+)", ModFileCategory.Main, "1.28.8", "Dinamik görünüm ve güncel mesh yükleme paketi.", "Gelişmiş component override ve stabilite iyileştirmeleri.", true, 1),
                new("ArchiveXL v1.21.0", "1.21.0", "Cyberpunk 2077 2.2", ModFileCategory.Old, "1.21.0", "2.2 oyun yaması için arşivlenmiş kararlı sürüm.", "2.2 kaynak kayıt düzeltmeleri.", false, 3),
                new("ArchiveXL v1.16.0", "1.16.0", "Cyberpunk 2077 2.13", ModFileCategory.Old, "1.16.0", "2.13 sürüm desteği.", "Özel karakter görünüm yuvalarında hata düzeltmeleri.", false, 4)
            ],
            [new("red4ext", "RED4ext", "https://github.com/wopss/RED4ext/releases", DependencyType.Required, "ArchiveXL native eklentisi RED4ext üzerinden yüklenir.")],
            []),

        // === BALDUR'S GATE 3 (2 real mods) ===
        new(
            "baldurs-gate-3", "tweaks", "bg3-script-extender",
            "Baldur's Gate 3 Script Extender (BG3SE)",
            "Norbyte",
            "https://github.com/Norbyte/bg3se/releases", "GitHub / Nexus Mods",
            "Baldur's Gate 3 için Lua/Osiris betik desteği, modlu kayıtlarda başarımları açma ve geliştirici konsolu.",
            "- Gelişmiş Lua & Osiris scripting API\n- Modlu oyunlarda Steam/GOG başarımlarını yeniden etkinleştirme\n- Otomatik güncelleyici desteği",
            "DWrite.dll dosyasını Baldur's Gate 3/bin klasörüne yerleştirin veya BG3 Mod Manager üzerinden kurun.",
            11800000, 6100000, 265000,
            ["dnd-5e", "qol"],
            ["Patch 8", "Patch 7", "Patch 6"],
            [
                new("BG3SE v33 (Güncel)", "v33", "BG3 Patch 7 / Patch 8", ModFileCategory.Main, "v33-20261012", "En güncel Lua API ve otomatik güncelleyici destekli yapı.", "Patch 8 uyumluluk iyileştirmeleri ve Lua genişletmeleri.", true, 1),
                new("BG3SE v32", "v32", "BG3 Patch 7 / 8", ModFileCategory.Old, "v32", "Ara dönem kararlı sürüm arşivi.", "Osiris olay izleme ve performans iyileştirmeleri.", false, 3),
                new("BG3SE v31", "v31", "BG3 Patch 7", ModFileCategory.Old, "v31", "Patch 7 dönemi kararlı yapı.", "Patch 7 telemetri ve bellek ofset uyarlaması.", false, 4)
            ],
            [],
            []),

        new(
            "baldurs-gate-3", "tweaks", "improved-ui-impui",
            "ImprovedUI (ImpUI)",
            "AlanaSP, ShinyHobo, Djmr, Zee, bibsan",
            "https://www.nexusmods.com/baldursgate3/mods/366", "Nexus Mods",
            "Karakter yaratma, envanter, aksiyon simgeleri ve uyarı pencerelerini genişleten temel UI çerçevesi.",
            "- Özel sınıf, ırk ve saç modları için genişletilmiş CC arayüzü\n- Rahatsız edici mod uyarı penceresini temizleme\n- Kontrolcü ve fare arayüzlerinde kararlılık",
            "BG3 Mod Manager ile .pak dosyasını içe aktarın ve yükleme sırasının üst kısmına yerleştirin.",
            14900000, 7400000, 312000,
            ["qol", "armor", "dnd-5e"],
            ["Patch 8", "Patch 7", "Patch 6"],
            [
                new("ImpUI v2.1.0.82 (Patch 7/8)", "2.1.0.82", "BG3 Patch 7 / Patch 8", ModFileCategory.Main, "2.1.0.82", "Assets birleştirilmiş sade ve güncel ImpUI paketi.", "Güncel yama UI uyumluluğu ve kontrolcü kaydırıcı düzeltmesi.", true, 1),
                new("ImpUI v2.0.x (Patch 7)", "2.0.0", "BG3 Patch 7", ModFileCategory.Old, "2.0.0-p7", "Patch 7 mimarisine geçilen yeniden yazılmış sürüm.", "ImprovedUI Assets ayrı dosyadan tek pakete birleştirildi.", false, 2),
                new("ImpUI Release + Assets (Patch 6)", "1.14.0-p6", "BG3 Patch 6", ModFileCategory.Old, "1.14.0-p6", "Patch 6 kayıtlarıyla devam eden oyuncular için arşiv.", "Patch 6 özel aksiyon kaynağı simge desteği.", false, 4)
            ],
            [],
            [new("Eski ImprovedUI Assets.pak", "Patch 7+ sürümünde eski Assets dosyası birlikte yüklü bırakılmamalıdır.")]),

        // === ELDEN RING (2 real mods) ===
        new(
            "elden-ring", "overhauls", "mod-engine-2",
            "Mod Engine 2",
            "soulsmods",
            "https://github.com/soulsmods/ModEngine2/releases", "GitHub",
            "Elden Ring ve diğer FromSoftware oyunları için oyun dosyalarını bozmadan mod ve harici DLL yükleyici.",
            "- config_eldenring.toml ile harici DLL (örn. ersc.dll) yükleme\n- Orijinal oyun arşivlerini değiştirmeden güvenli modlama\n- Çevrimdışı modlu profil başlatma betikleri",
            "Arşivi ayrı bir klasöre çıkarın, mod dosyalarını 'mod' klasörüne koyun ve launchmod_eldenring.bat ile başlatın.",
            9400000, 4800000, 178000,
            ["souls", "balance"],
            ["1.16", "1.12"],
            [
                new("Mod Engine 2 v2.1.0.0", "2.1.0.0", "Elden Ring 1.12 – 1.16", ModFileCategory.Main, "2.1.0.0", "Shadow of the Erdtree sonrası kararlı ana yükleyici.", "external_dlls yükleme kararlılığı ve dosya yönlendirme iyileştirmesi.", true, 1),
                new("Mod Engine 2 v2.0.0-preview4", "2.0.0-p4", "Elden Ring 1.10 – 1.12", ModFileCategory.Old, "2.0.0-p4", "Önceki önizleme yapısı arşivi.", "TOML yapılandırma desteği ve geliştirilmiş loglama.", false, 3),
                new("Mod Engine 2 v2.0.0-preview3", "2.0.0-p3", "Elden Ring 1.09", ModFileCategory.Old, "2.0.0-p3", "Eski oyun sürümleri için arşivlenmiş yapı.", "İlk Elden Ring dosya override desteği.", false, 5)
            ],
            [],
            [new("Easy Anti-Cheat (EAC)", "Mod Engine 2 yalnızca çevrimdışı oturumda kullanılmalıdır; resmi sunuculara modla bağlanmayın.")]),

        new(
            "elden-ring", "coop", "elden-ring-seamless-coop",
            "Seamless Co-op",
            "Yui",
            "https://www.nexusmods.com/eldenring/mods/510", "Nexus Mods / GitHub",
            "Lands Between'i arkadaşlarınızla kesintisiz, sınırsız ve resmi sunuculardan izole şekilde oynamanızı sağlar.",
            "- Boss sonrası dağılmayan kesintisiz eşli oturum\n- Paylaşılan harita/Grace ilerlemesi ve özel kayıt dosyası (.co2)\n- Resmi sunuculara ve anti-cheat'e dokunmadan güvenli çok oyunculu",
            "Paketi Elden Ring/Game klasörüne çıkarın, ersc_settings.ini dosyasına oturum şifresi yazın ve ersc_launcher.exe ile açın.",
            13200000, 6900000, 398000,
            ["multiplayer", "souls"],
            ["1.16", "1.12"],
            [
                new("Seamless Co-op v2.0.2 (Nexus Güncel)", "2.0.2", "Elden Ring 1.16", ModFileCategory.Main, "2.0.2", "Güncel yama ve DLC uyumlu ana sürüm.", "İstila/senkronizasyon hataları ve oturum bağlantı iyileştirmeleri.", true, 1),
                new("Seamless Co-op v1.9.3", "1.9.3", "Elden Ring 1.16", ModFileCategory.Old, "1.9.3", "GitHub kararlı ara sürümü.", "At çağırma ve Grace dinlenme senkronizasyonu düzeltildi.", false, 2),
                new("Seamless Co-op v1.9.2", "1.9.2", "Elden Ring 1.12+", ModFileCategory.Old, "1.9.2", "Shadow of the Erdtree dönemi kararlı yapı.", "DLC bölge geçişleri ve boss arenası hata düzeltmeleri.", false, 3)
            ],
            [new("mod-engine-2", "Mod Engine 2 (Opsiyonel Entegrasyon)", "https://github.com/soulsmods/ModEngine2/releases", DependencyType.Optional, "Diğer modlarla birlikte kullanırken ersc.dll dosyasını external_dlls altına ekleyin.")],
            [new("Eski Elden Mod Loader", "Modern sürümlerde ersc.dll yüklemek için Mod Engine 2 tercih edilmelidir.")]),

        // === THE WITCHER 3: WILD HUNT (2 real mods) ===
        new(
            "witcher-3", "graphics", "witcher-3-hd-reworked-project",
            "The Witcher 3 HD Reworked Project (NextGen)",
            "Halk Hogan PL",
            "https://www.nexusmods.com/witcher3/mods/1021", "Nexus Mods",
            "The Witcher 3 dünyasındaki dokuları, kayaları, yapıları ve nesneleri neredeyse hiç FPS kaybı olmadan yeniler.",
            "- Yüksek çözünürlüklü dokular ve geliştirilmiş LOD modelleri\n- Next-Gen (4.04+) görsel sanat yönetimine tam sadakat\n- Performans dostu sıkıştırma",
            "Mods klasörüne kopyalayın; başka doku modlarıyla kullanıyorsanız önceliği mod yöneticisi veya Script Merger ile belirleyin.",
            11400000, 6200000, 342000,
            ["next-gen", "lore-friendly"],
            ["4.04", "1.32"],
            [
                new("HDRP NextGen Edition v20.0-fixed", "20.0-fixed", "Witcher 3 Next-Gen 4.04+", ModFileCategory.Main, "20.0-fixed", "NextGen Edition için düzeltilmiş en güncel doku paketi.", "Nadir mesh doku kayması ve gölgelendirme hataları giderildi.", true, 1),
                new("HDRP NextGen Edition v20.0", "20.0", "Witcher 3 Next-Gen 4.04", ModFileCategory.Old, "20.0", "İlk büyük NextGen Edition sürümü.", "Tüm kıtalarda yenilenmiş 4K/2K materyaller ve modeller.", false, 2),
                new("HDRP Ultimate v12.0 (Classic 1.32)", "12.0", "Witcher 3 Classic 1.32", ModFileCategory.Old, "12.0-classic", "Klasik 1.32 sürümü oyuncuları için efsanevi arşiv.", "Klasik motor için optimize edilmiş dokular.", false, 3)
            ],
            [],
            [new("Diğer 4K Doku Paketleri", "Bundle doku çakışmaları birleştirilemez; yükleme önceliği belirlenmelidir.")]),

        new(
            "witcher-3", "combat", "witcher-3-script-merger",
            "Script Merger",
            "AnotherSymbiote / Community",
            "https://www.nexusmods.com/witcher3/mods/484", "Nexus Mods",
            "Birden fazla Witcher 3 modunun aynı `.ws` script dosyalarında oluşturduğu çakışmaları tespit eder ve birleştirir.",
            "- KDiff3 entegrasyonu ile üç yönlü otomatik/manuel birleştirme\n- Next-Gen 4.04+ script yapılarıyla uyumlu algılama\n- Yükleme sırası çakışma raporu",
            "Arşivi oyun klasörü dışındaki bir dizine çıkarın, WitcherScriptMerger.exe ile oyun yolunu seçip tarama başlatın.",
            8900000, 4600000, 189000,
            ["next-gen", "combat"],
            ["4.04", "1.32"],
            [
                new("Script Merger v0.6.5 (Next-Gen Fork)", "0.6.5", "Witcher 3 4.04+ / 1.32", ModFileCategory.Main, "0.6.5", "Topluluk güncellemeli kararlı script birleştirici.", "Next-Gen klasör yapısı ve UTF-8 kodlama uyumluluk iyileştirmesi.", true, 1),
                new("Script Merger v0.6.4", "0.6.4", "Witcher 3 1.32", ModFileCategory.Old, "0.6.4", "Klasik GOTY/1.32 kurulumları için arşiv.", "XML ve bundle listeleme hızlandırması.", false, 3),
                new("Script Merger v0.6.2", "0.6.2", "Witcher 3 1.31 – 1.32", ModFileCategory.Old, "0.6.2", "İlk kararlı topluluk araçlarından biri.", "KDiff3 otomatik tetikleme düzeltmeleri.", false, 5)
            ],
            [],
            []),

        // === MINECRAFT (4 real mods - Modrinth) ===
        new(
            "minecraft", "frameworks", "fabric-api",
            "Fabric API",
            "modmuss50 & FabricMC",
            "https://modrinth.com/mod/fabric-api/versions", "Modrinth",
            "Fabric modlarının çoğunun kullandığı temel kanca (hook) ve birlikte çalışabilirlik kütüphanesi.",
            "- Hafif, modüler ve hızlı güncellenen çekirdek API\n- Sodium, Iris, mod menüleri ve yüzlerce eklentinin ön koşulu\n- Her Minecraft ana sürümü için ayrı paket",
            "Fabric Loader kurduktan sonra uygun Minecraft sürümünün .jar dosyasını .minecraft/mods klasörüne kopyalayın.",
            68500000, 32100000, 492000,
            ["optimization", "qol"],
            ["26.4", "1.21.4", "1.21.1", "1.20.4"],
            [
                new("Fabric API 0.169.2+26.4", "0.169.2+26.4", "Minecraft 26.4 (Fabric)", ModFileCategory.Main, "0.169.2-mc26.4", "Minecraft 26.4 için güncel Fabric API sürümü.", "26.4 kaynak ve veri paketi kancaları eklendi.", true, 1),
                new("Fabric API 0.114.0+1.21.1", "0.114.0+1.21.1", "Minecraft 1.21.1 (Fabric)", ModFileCategory.Old, "0.114.0-mc1.21.1", "1.21.1 modpack'leri için yaygın kararlı sürüm.", "1.21.1 ağ ve render API düzeltmeleri.", false, 2),
                new("Fabric API 0.110.5+1.21.4", "0.110.5+1.21.4", "Minecraft 1.21.4 (Fabric)", ModFileCategory.Old, "0.110.5-mc1.21.4", "1.21.4 sürümü için kararlı API.", "1.21.4 istemci olay kancaları güncellendi.", false, 2),
                new("Fabric API 0.97.2+1.20.4", "0.97.2+1.20.4", "Minecraft 1.20.4 (Fabric)", ModFileCategory.Old, "0.97.2-mc1.20.4", "1.20.4 sunucuları ve paketleri için arşiv.", "1.20.4 bellek sızıntısı ve uyum düzeltmeleri.", false, 3)
            ],
            [],
            []),

        new(
            "minecraft", "graphics", "sodium",
            "Sodium",
            "JellySquid / CaffeineMC",
            "https://modrinth.com/mod/sodium/versions", "Modrinth",
            "Minecraft istemcisi için FPS'i dramatik şekilde artıran ve mikro takılmaları azaltan açık kaynak render motoru.",
            "- Modern OpenGL chunk çizim hattı ile büyük FPS artışı\n- Vanilla görselliğe tam sadakat\n- Iris Shaders ve Lithium ile kusursuz uyum",
            "Fabric Loader ve ilgili Fabric API ile birlikte .minecraft/mods klasörüne ekleyin.",
            54200000, 26800000, 615000,
            ["optimization", "shaders"],
            ["26.4", "1.21.4", "1.21.1", "1.20.4"],
            [
                new("Sodium mc26.4-0.9.4", "mc26.4-0.9.4", "Minecraft 26.4 (Fabric)", ModFileCategory.Main, "mc26.4-0.9.4", "Minecraft 26.4 için en güncel render motoru.", "Gölgelendirme önbelleği ve bellek ayak izi iyileştirildi.", true, 1),
                new("Sodium mc1.21.1-0.8.15", "mc1.21.1-0.8.15-fabric", "Minecraft 1.21.1 (Fabric)", ModFileCategory.Old, "mc1.21.1-0.8.15", "1.21.1 için en kararlı Sodium yapısı.", "Iris 1.8.x uyumluluğu ve chunk yükleme optimizasyonu.", false, 2),
                new("Sodium mc1.21.4-0.6.x", "mc1.21.4-0.6.9-fabric", "Minecraft 1.21.4 (Fabric)", ModFileCategory.Old, "mc1.21.4-0.6.9", "1.21.4 uyumlu arşiv sürümü.", "1.21.4 doku atlası iyileştirmeleri.", false, 2),
                new("Sodium mc1.20.4-0.5.8", "mc1.20.4-0.5.8-fabric", "Minecraft 1.20.4 (Fabric)", ModFileCategory.Old, "mc1.20.4-0.5.8", "1.20.4 kurulumları için arşiv.", "Düşük VRAM sistemlerde kararlılık düzeltmesi.", false, 3)
            ],
            [new("fabric-api", "Fabric API", "https://modrinth.com/mod/fabric-api/versions", DependencyType.Optional, "Ekran yapılandırma ve mod entegrasyonları için önerilir.")],
            [new("OptiFine", "Sodium ve OptiFine aynı profilde birlikte çalıştırılamaz.")]),

        new(
            "minecraft", "graphics", "iris-shaders",
            "Iris Shaders",
            "coderbot & IMS",
            "https://modrinth.com/mod/iris/versions", "Modrinth",
            "Sodium üzerinde çalışan, OptiFine shader paketleriyle uyumlu modern shader yükleyici.",
            "- Yüksek FPS ile Complementary, BSL ve SEUS shader desteği\n- Oyun içi shader paketi değiştirme ve canlı yeniden yükleme\n- Sodium ile tam entegrasyon",
            "Eşleşen Minecraft ve Sodium sürümüyle birlikte .minecraft/mods klasörüne ekleyin; shader .zip dosyalarını shaderpacks klasörüne atın.",
            38900000, 19400000, 402000,
            ["shaders", "optimization"],
            ["26.4", "1.21.4", "1.21.1", "1.20.4"],
            [
                new("Iris Shaders 1.12.3+26.4", "1.12.3+26.4", "Minecraft 26.4 (Fabric)", ModFileCategory.Main, "1.12.3-mc26.4", "Minecraft 26.4 + Sodium 0.9.x uyumlu sürüm.", "Yeni gölge haritası önbelleği ve shader hata raporu.", true, 1),
                new("Iris Shaders 1.8.2+1.21.4", "1.8.2+1.21.4", "Minecraft 1.21.4 (Fabric)", ModFileCategory.Old, "1.8.2-mc1.21.4", "1.21.4 için kararlı shader yükleyici.", "Sodium 0.6.x ile entegrasyon iyileştirmesi.", false, 2),
                new("Iris Shaders 1.8.0+1.21.1", "1.8.0+1.21.1", "Minecraft 1.21.1 (Fabric)", ModFileCategory.Old, "1.8.0-mc1.21.1", "1.21.1 modpack'leri için yaygın sürüm.", "Compute shader ve sis optimizasyonları.", false, 2)
            ],
            [new("sodium", "Sodium", "https://modrinth.com/mod/sodium/versions", DependencyType.Required, "Iris Shaders aynı Minecraft sürümüne uygun Sodium gerektirir.")],
            [new("OptiFine", "Iris Shaders OptiFine ile uyumsuzdur.")]),

        new(
            "minecraft", "frameworks", "lithium",
            "Lithium",
            "JellySquid / CaffeineMC",
            "https://modrinth.com/mod/lithium/versions", "Modrinth",
            "Oyun mekaniklerini değiştirmeden fizik, yapay zekâ ve sunucu tick performansını optimize eden genel amaçlı mod.",
            "- Mob AI, çarpışma ve blok tick döngülerinde %30'a varan hızlanma\n- Tek oyunculu ve sunucu tarafında çalışır\n- Vanilla davranışlarla birebir uyum",
            "Fabric mods klasörüne bırakmanız yeterlidir; isteğe bağlı olarak istemci veya sunucuya kurulabilir.",
            41600000, 21300000, 318000,
            ["optimization", "survival"],
            ["26.4", "1.21.4", "1.21.1", "1.20.4"],
            [
                new("Lithium mc26.4-0.27.0", "mc26.4-0.27.0", "Minecraft 26.4 (Fabric)", ModFileCategory.Main, "mc26.4-0.27.0", "26.4 sunucu ve tek oyunculu optimizasyon sürümü.", "Chunk ve entity tarama döngüleri optimize edildi.", true, 1),
                new("Lithium mc1.21.4-0.14.7", "mc1.21.4-0.14.7", "Minecraft 1.21.4 (Fabric)", ModFileCategory.Old, "mc1.21.4-0.14.7", "1.21.4 kararlı arşiv sürümü.", "Yapay zekâ pathfinding önbelleği düzeltildi.", false, 2),
                new("Lithium mc1.21.1-0.13.0", "mc1.21.1-0.13.0", "Minecraft 1.21.1 (Fabric)", ModFileCategory.Old, "mc1.21.1-0.13.0", "1.21.1 sunucuları için yaygın sürüm.", "Redstone ve hopper tick iyileştirmeleri.", false, 2)
            ],
            [],
            []),

        // === GRAND THEFT AUTO V (2 real mods) ===
        new(
            "gta-v", "frameworks", "script-hook-v",
            "Script Hook V + Native Trainer",
            "Alexander Blade",
            "https://www.dev-c.com/gtav/scripthookv/", "dev-c.com",
            "GTA V hikâye modunda özel `.asi` script eklentilerinin ve Native Trainer'ın çalışmasını sağlayan temel kütüphane.",
            "- ScriptHookV.dll ve dinput8.dll ASI yükleyicisi\n- Dahili Native Trainer (araç, hava, karakter kontrolü)\n- GTA Online algılandığında kendini otomatik kapatma güvenliği",
            "ScriptHookV.dll ve dinput8.dll dosyalarını GTA5.exe'nin bulunduğu ana klasöre kopyalayın. Yalnızca hikâye modunda kullanın.",
            45800000, 23400000, 520000,
            ["scripts", "realism"],
            ["1.0.3889.0", "1.70", "1.69"],
            [
                new("Script Hook V v3889.0 / 1158.13", "3889.0", "GTA V 1.0.3889.0", ModFileCategory.Main, "v3889.0", "Güncel GTA V sürümü için ana kütüphane.", "1.0.3889.0 oyun yaması bellek imzaları güncellendi.", true, 1),
                new("Script Hook V v3411.0 (1.70 Arşiv)", "3411.0", "GTA V 1.0.3411.0 (1.70)", ModFileCategory.Old, "v3411.0", "1.70 sürümünde kalan oyuncular için arşiv.", "1.70 patch uyumluluk güncellemesi.", false, 3),
                new("Script Hook V v3258.0 (1.69 Arşiv)", "3258.0", "GTA V 1.0.3258.0 (1.69)", ModFileCategory.Old, "v3258.0", "1.69 eski sürüm referans paketi.", "1.69 native fonksiyon tablosu güncellendi.", false, 4)
            ],
            [],
            [new("GTA Online", "Modlu kurulumla GTA Online'a girmeye çalışmak hesap kısıtlamasına yol açar.")]),

        new(
            "gta-v", "ui", "menyoo-pc",
            "Menyoo PC (Single-Player Trainer)",
            "MAFINS / Community Maintainers",
            "https://www.gta5-mods.com/scripts/menyoo-pc-sp", "GTA5-Mods / GitHub",
            "GTA V hikâye modu için gelişmiş trainer ve nesne yerleştirme (Object Spooner) aracı.",
            "- Gerçek zamanlı sahne ve nesne düzenleme (Object Spooner)\n- Araç modifikasyonu, hava durumu ve ışınlanma menüsü\n- Topluluk tarafından sürdürülen Menyoo 2.0+ dalı",
            "Script Hook V kurduktan sonra Menyoo.asi ve menyooStuff klasörünü GTA5.exe yanına kopyalayın (F8 ile açılır).",
            24100000, 12800000, 384000,
            ["scripts", "hud", "story"],
            ["1.0.3889.0", "1.70", "1.69"],
            [
                new("Menyoo 2.0+ (Topluluk Güncel)", "2.0.5", "GTA V 1.70 / 1.0.3889.0", ModFileCategory.Main, "2.0.5", "Güncel DLC araçları ve nesneleri eklenmiş sürüm.", "Yeni DLC araç listeleri ve stabilite iyileştirmeleri.", true, 1),
                new("Menyoo 1.8.1 (Klasik)", "1.8.1", "GTA V 1.69", ModFileCategory.Old, "1.8.1", "Klasik MAFINS sürümü arşivi.", "Son klasik güncelleme paketi.", false, 3),
                new("Menyoo 1.6.0", "1.6.0", "GTA V Eski Sürüm", ModFileCategory.Old, "1.6.0", "Eski Object Spooner haritaları için uyumlu arşiv.", "Kayıtlı XML sahne uyumluluğu.", false, 5)
            ],
            [new("script-hook-v", "Script Hook V", "https://www.dev-c.com/gtav/scripthookv/", DependencyType.Required, "Menyoo.asi yüklemek için Script Hook V zorunludur.")],
            []),

        // === STARDEW VALLEY (2 real mods) ===
        new(
            "stardew-valley", "frameworks", "smapi",
            "SMAPI (Stardew Modding API)",
            "Pathoschild",
            "https://smapi.io", "smapi.io / Nexus Mods",
            "Stardew Valley için resmi olarak desteklenen, otomatik güncelleme kontrollü mod yükleyici.",
            "- Hata raporlama ve güncelleme kontrol konsolu\n- Stardew Valley 1.6+ modlarının neredeyse tamamı için zorunlu temel\n- Windows, Linux ve macOS desteği",
            "SMAPI yükleyicisini çalıştırın, Steam başlatma seçeneğine konsolda verilen satırı ekleyin ve modları Mods klasörüne koyun.",
            27400000, 14900000, 512000,
            ["cozy", "qol"],
            ["1.6.15", "1.6.14", "1.6.8"],
            [
                new("SMAPI 4.5.2 (Güncel)", "4.5.2", "Stardew Valley 1.6.14+", ModFileCategory.Main, "4.5.2", "Stardew Valley 1.6.14/1.6.15 için kararlı SMAPI sürümü.", "Oyun güncelleme uyumluluğu ve geliştirilmiş hata izleme.", true, 1),
                new("SMAPI 4.1.10", "4.1.10", "Stardew Valley 1.6.14", ModFileCategory.Old, "4.1.10", "Önceki yaygın kararlı sürüm arşivi.", "Mod günlüğü performans ve kayıt koruması iyileştirmeleri.", false, 3),
                new("SMAPI 4.0.8", "4.0.8", "Stardew Valley 1.6.8", ModFileCategory.Old, "4.0.8", "1.6.8 sürümü kullanan paketler için arşiv.", "Stardew Valley 1.6 erken dönem düzeltmeleri.", false, 4)
            ],
            [],
            []),

        new(
            "stardew-valley", "qol", "content-patcher",
            "Content Patcher",
            "Pathoschild",
            "https://www.nexusmods.com/stardewvalley/mods/1915", "Nexus Mods",
            "Orijinal XNB dosyalarını bozmadan dinamik görsel, harita, diyalog ve etkinlik paketleri yüklemeyi sağlayan altyapı.",
            "- Mevsimsel, hava durumuna ve ilişkiye göre dinamik varlık değişimi\n- Çiftlik ve görsel revizyon modlarının ana gereksinimi\n- Kayıt dosyasına güvenli ekleme/çıkarma",
            "SMAPI kurduktan sonra Content Patcher klasörünü Stardew Valley/Mods dizinine çıkarın.",
            21600000, 11800000, 396000,
            ["cozy", "qol", "automation"],
            ["1.6.15", "1.6.14", "1.6.8"],
            [
                new("Content Patcher 2.6.1", "2.6.1", "Stardew Valley 1.6.14+ (SMAPI 4.1+)", ModFileCategory.Main, "2.6.1", "Stardew 1.6 ve SMAPI 4.x için güncel sürüm.", "Yeni dinamik token ve harita yaması desteği.", true, 1),
                new("Content Patcher 2.4.3", "2.4.3", "Stardew Valley 1.6.8+ (SMAPI 4.0+)", ModFileCategory.Old, "2.4.3", "Önceki 2.x kararlı sürüm arşivi.", "Performans iyileştirmeleri ve içerik paketi doğrulaması.", false, 3),
                new("Content Patcher 2.0.0", "2.0.0", "Stardew Valley 1.6.0", ModFileCategory.Old, "2.0.0", "1.6 ana güncellemesiyle gelen sürüm.", "1.6 veri yapısı dönüşümü.", false, 4)
            ],
            [new("smapi", "SMAPI (Stardew Modding API)", "https://smapi.io", DependencyType.Required, "Content Patcher bir SMAPI modudur.")],
            []),

        // === MOUNT & BLADE II: BANNERLORD (2 real mods) ===
        new(
            "bannerlord", "frameworks", "bannerlord-harmony",
            "Bannerlord.Harmony",
            "BUTR Team",
            "https://www.nexusmods.com/mountandblade2bannerlord/mods/2006", "Nexus Mods / GitHub",
            "Diğer modların oyun kodunu güvenli şekilde yamamasını sağlayan, mod listesinin en üstünde yer alması gereken çekirdek.",
            "- Çalışma zamanı C# metot yamalama (Harmony)\n- ButterLib, UIExtenderEx ve MCM için zorunlu temel\n- Bannerlord başlatıcısında Native modüllerden önce yüklenir",
            "Modules klasörüne çıkarın ve Bannerlord Launcher'da tüm resmi modüllerin en üstünde etkinleştirin.",
            14700000, 7800000, 274000,
            ["medieval", "overhaul"],
            ["1.2.12", "1.2.9"],
            [
                new("Bannerlord.Harmony v2.4.3.251", "2.4.3.251", "Bannerlord 1.2.12+", ModFileCategory.Main, "2.4.3.251", "Güncel Bannerlord sürümleri için ana paket.", "Harmony çekirdeği ve yükleme kontrolü güncellendi.", true, 1),
                new("Bannerlord.Harmony v2.3.3.207", "2.3.3.207", "Bannerlord 1.2.9 – 1.2.11", ModFileCategory.Old, "2.3.3.207", "1.2.9 dönemi yaygın kararlı sürüm.", "Windows Store / Xbox PC sürüm uyumluluğu eklendi.", false, 3),
                new("Bannerlord.Harmony v2.2.2.145", "2.2.2.145", "Bannerlord 1.1.x", ModFileCategory.Old, "2.2.2.145", "Eski büyük mod paketleri için arşiv.", "Legacy modül yükleme uyumluluğu.", false, 5)
            ],
            [],
            []),

        new(
            "bannerlord", "frameworks", "bannerlord-butterlib",
            "Bannerlord.ButterLib",
            "BUTR Team",
            "https://www.nexusmods.com/mountandblade2bannerlord/mods/2018", "Nexus Mods / GitHub",
            "Bannerlord mod geliştiricileri için ortak loglama, çökme raporu ve yardımcı kütüphane paketi.",
            "- Ayrıntılı çökme raporu (Crash Report) penceresi\n- Alt modül yönetimi ve yapılandırma köprüsü\n- Harmony hemen altında yüklenen temel kütüphane",
            "Bannerlord.Harmony'nin hemen altında, UIExtenderEx ve Native modüllerden önce etkinleştirin.",
            11900000, 6300000, 198000,
            ["medieval", "ai", "overhaul"],
            ["1.2.12", "1.2.9"],
            [
                new("ButterLib v2.10.1", "2.10.1", "Bannerlord 1.2.12+", ModFileCategory.Main, "2.10.1", "Harmony 2.4.x uyumlu güncel kütüphane.", "Çökme yakalayıcı ve günlüğü geliştirildi.", true, 1),
                new("ButterLib v2.9.10", "2.9.10", "Bannerlord 1.2.9 – 1.2.11", ModFileCategory.Old, "2.9.10", "1.2.9 mod listeleri için kararlı sürüm.", "Alt modül olay dağıtımı iyileştirmesi.", false, 3),
                new("ButterLib v2.8.15", "2.8.15", "Bannerlord 1.2.7", ModFileCategory.Old, "2.8.15", "Eski kayıtlar için arşivlenmiş sürüm.", "MBSubModuleBase uyumluluk düzeltmeleri.", false, 5)
            ],
            [new("bannerlord-harmony", "Bannerlord.Harmony", "https://www.nexusmods.com/mountandblade2bannerlord/mods/2006", DependencyType.Required, "ButterLib, yükleme sırasında Harmony gerektirir.")],
            []),

        // === RED DEAD REDEMPTION 2 (2 real mods) ===
        new(
            "rdr2", "frameworks", "scripthookrdr2",
            "ScriptHookRDR2",
            "Alexander Blade",
            "https://www.dev-c.com/rdr2/scripthookrdr2/", "dev-c.com",
            "Red Dead Redemption 2 hikâye modunda özel `.asi` script modlarını çalıştırmak için zorunlu çekirdek kütüphane.",
            "- ScriptHookRDR2.dll ve dinput8.dll ASI yükleyicisi\n- Rampage Trainer ve yüzlerce senaryo modunun ön koşulu\n- Çevrimiçi mod algılandığında otomatik koruma",
            "ScriptHookRDR2.dll ve dinput8.dll dosyalarını RDR2.exe'nin bulunduğu ana klasöre kopyalayın. Yalnızca hikâye modunda kullanın.",
            16200000, 8900000, 294000,
            ["western", "immersion"],
            ["1491.50", "1436.28"],
            [
                new("ScriptHookRDR2 v1.0.1491.50", "1491.50", "RDR2 Build 1491.50", ModFileCategory.Main, "1491.50", "Güncel RDR2 sürümü için kararlı script kütüphanesi.", "1491.50 patch uyumluluk ofsetleri.", true, 1),
                new("ScriptHookRDR2 v1.0.1491.17", "1491.17", "RDR2 Build 1491.17", ModFileCategory.Old, "1491.17", "Önceki ara güncelleme sürümü.", "1491.17 kararlılık yaması.", false, 3),
                new("ScriptHookRDR2 v1.0.1436.28", "1436.28", "RDR2 Build 1436.28", ModFileCategory.Old, "1436.28", "Eski sürüm kurulumları için arşiv.", "1436.28 bellek eşlemeleri.", false, 4)
            ],
            [],
            [new("Red Dead Online", "Modlu kurulumla çevrimiçi moda girmeyin.")]),

        new(
            "rdr2", "world", "rampage-trainer-rdr2",
            "Rampage Trainer",
            "RampageDev",
            "https://www.nexusmods.com/reddeadredemption2/mods/233", "Nexus Mods / GitHub",
            "RDR2 hikâye modu için kapsamlı tek oyunculu trainer, dünya kontrolü ve sahne düzenleme menüsü.",
            "- Hava durumu, zaman, karakter ve at özelleştirme\n- Özel nesne/NPC doğurma ve ışınlanma\n- Özelleştirilebilir modern arayüz temaları",
            "Önce ScriptHookRDR2 kurun; Rampage.asi ve RampageFiles klasörünü RDR2 ana dizinine kopyalayın (F5 ile açılır).",
            12800000, 7100000, 326000,
            ["western", "story", "immersion"],
            ["1491.50", "1436.28"],
            [
                new("Rampage Trainer v1.6.9", "1.6.9", "RDR2 Build 1491.50", ModFileCategory.Main, "1.6.9", "En güncel özellik ve tema güncellemesi.", "Menü duyarlılığı ve yeni senaryo seçenekleri eklendi.", true, 1),
                new("Rampage Trainer v1.6.8", "1.6.8", "RDR2 Build 1491.50", ModFileCategory.Old, "1.6.8", "Yaygın kararlı sürüm arşivi.", "Özel NPC/araç doğurma düzeltmeleri.", false, 2),
                new("Rampage Trainer v1.6.7", "1.6.7", "RDR2 Build 1436.28+", ModFileCategory.Old, "1.6.7", "Önceki sürüm arşivi.", "Arayüz kısayol ve dil dosyası iyileştirmeleri.", false, 4)
            ],
            [new("scripthookrdr2", "ScriptHookRDR2", "https://www.dev-c.com/rdr2/scripthookrdr2/", DependencyType.Required, "Rampage.asi için ScriptHookRDR2 zorunludur.")],
            []),

        // === FALLOUT 4 (2 real mods) ===
        new(
            "fallout-4", "frameworks", "f4se",
            "F4SE (Fallout 4 Script Extender)",
            "ianpatt, behippo, purplelunchbox",
            "https://f4se.silverlock.org", "Silverlock / Nexus Mods",
            "Fallout 4 için temel komut dosyası ve C++ DLL eklenti genişleticisi.",
            "- Gelişmiş Papyrus fonksiyonları ve eklenti yükleyici\n- MCM, Buffout 4 ve yüzlerce derin mod için zorunlu temel\n- Next-Gen (1.10.984 / 1.11.240) ve Old-Gen (1.10.163) desteği",
            "Dosyaları Fallout4.exe'nin bulunduğu klasöre çıkarın ve oyunu f4se_loader.exe ile başlatın.",
            19100000, 9900000, 365000,
            ["wasteland", "survival"],
            ["1.11.240", "1.10.984", "1.10.163"],
            [
                new("F4SE 0.7.9 (Runtime 1.11.240)", "0.7.9", "Fallout 4 1.11.240", ModFileCategory.Main, "0.7.9", "Güncel Fallout 4 runtime sürümü için ana loader.", "1.11.240 adres eşlemeleri ve loader uyumluluğu.", true, 1),
                new("F4SE 0.7.2 (Next-Gen 1.10.984)", "0.7.2", "Fallout 4 1.10.984", ModFileCategory.Old, "0.7.2", "Next-Gen 1.10.984 sürümünde sabit oyuncular için arşiv.", "1.10.984 Steam/GOG uyumluluğu.", false, 2),
                new("F4SE 0.6.23 (Old-Gen 1.10.163)", "0.6.23", "Fallout 4 1.10.163", ModFileCategory.Old, "0.6.23", "Klasik 1.10.163 downgrade listeleri için efsanevi sürüm.", "1.10.163 dönemi son kararlı yapı.", false, 2)
            ],
            [],
            [new("Uyumsuz Fallout4.exe", "F4SE yalnızca eşleşen oyun çalıştırılabilir sürümüyle açılır.")]),

        new(
            "fallout-4", "combat", "ufo4p",
            "Unofficial Fallout 4 Patch (UFO4P)",
            "Arthmoor & Unofficial Patch Project Team",
            "https://www.nexusmods.com/fallout4/mods/4598", "Nexus Mods / AFK Mods",
            "Fallout 4 ve resmi DLC'lerindeki yüzlerce görev, yerleşim ve oynanış hatasını düzelten kapsamlı yama.",
            "- Görev ilerlemesini tıkayan hataların toplu onarımı\n- Tüm resmi DLC'lerle entegre yerleşim düzeltmeleri\n- Modern mod listelerinin temel gereksinimi",
            "Tüm resmi DLC'lerin hemen altında, diğer modlardan önce yükleyin.",
            17400000, 8800000, 412000,
            ["wasteland", "survival"],
            ["1.11.240", "1.10.984", "1.10.163"],
            [
                new("UFO4P 2.2.2a (Güncel)", "2.2.2a", "Fallout 4 1.11.221+", ModFileCategory.Main, "2.2.2a", "Güncel Fallout 4 sürümü için ana hata düzeltme paketi.", "NPC ve görev script düzeltmeleri güncellendi.", true, 1),
                new("UFO4P 2.1.7 (Next-Gen 1.10.984)", "2.1.7", "Fallout 4 1.10.984", ModFileCategory.Old, "2.1.7", "1.10.984 sürümü için kararlı arşiv.", "Next-Gen DLC kaynak eşleşmeleri onarıldı.", false, 3),
                new("UFO4P 2.1.5 (Old-Gen 1.10.163)", "2.1.5", "Fallout 4 1.10.163", ModFileCategory.Old, "2.1.5", "Downgrade edilmiş 1.10.163 kurulumları için arşiv.", "Old-Gen son kararlı yama.", false, 3)
            ],
            [],
            []),

        // === TERRARIA (2 real mods) ===
        new(
            "terraria", "combat", "calamity-mod",
            "Calamity Mod",
            "Fabsol & Calamity Mod Team",
            "https://calamitymod.com", "Steam Workshop / GitHub",
            "Terraria'ya düzinelerce yeni boss, biyom, sınıf mekaniği ve zorluk kademesi ekleyen dev içerik modu.",
            "- Revengeance ve Death gibi özel zorluk modları\n- Moon Lord sonrası devasa endgame ilerleyişi\n- Yüzlerce yeni silah, zırh ve orkestral müzik uyumu",
            "tModLoader Steam Atölyesi üzerinden Calamity Mod araması yaparak abone olun ve oyun içinden etkinleştirin.",
            22400000, 11700000, 628000,
            ["bosses", "combat", "pixel"],
            ["1.4.4.9", "1.4.3.6"],
            [
                new("Calamity Mod v2.2.2 (tModLoader 1.4.4)", "2.2.2", "Terraria / tModLoader 1.4.4.9", ModFileCategory.Main, "2.2.2", "Güncel tModLoader 1.4.4 için tam içerik sürümü.", "Boss dengelemeleri, performans ve eşli oyun düzeltmeleri.", true, 1),
                new("Calamity Mod v2.0.4.x", "2.0.4.3", "Terraria / tModLoader 1.4.4", ModFileCategory.Old, "2.0.4.3", "Yaygın önceki kararlı sürüm arşivi.", "Yeni sprite güncellemeleri ve biome revizyonu.", false, 2),
                new("Calamity Mod v2.0.2 (Legacy 1.4.3)", "2.0.2.3", "Terraria / tModLoader 1.4.3.6", ModFileCategory.Old, "2.0.2.3", "1.4.3.6 sunucuları için arşivlenmiş sürüm.", "1.4.3.6 dönemi son kararlı yapı.", false, 4)
            ],
            [new(null, "tModLoader", "https://www.tmodloader.net", DependencyType.Required, "Calamity Mod yalnızca tModLoader üzerinden çalışır.")],
            []),

        new(
            "terraria", "frameworks", "magic-storage",
            "Magic Storage",
            "blushiemagic / absoluteAquarian",
            "https://github.com/blushiemagic/MagicStorage/releases", "Steam Workshop / GitHub",
            "Yüzlerce sandığı tek bir merkezi arayüzde ve arama destekli üretim terminalinde birleştiren yaşam kalitesi modu.",
            "- Arama, sıralama ve tarif filtrelemeli merkezi depo\n- Büyük içerik modlarıyla (Calamity, Thorium) tam uyum\n- Uzaktan erişim ve çok oyunculu desteği",
            "tModLoader Steam Atölyesi üzerinden Magic Storage modunu etkinleştirin; oyunda Storage Heart inşa ederek başlayın.",
            18900000, 9800000, 495000,
            ["pixel", "coop"],
            ["1.4.4.9", "1.4.3.6"],
            [
                new("Magic Storage v0.6.0.3 (1.4.4)", "0.6.0.3", "Terraria / tModLoader 1.4.4.9", ModFileCategory.Main, "0.6.0.3", "1.4.4 tModLoader için güncel merkezi depolama paketi.", "Çok oyunculu senkronizasyon ve arama hızlandırması.", true, 1),
                new("Magic Storage v0.5.7.10 (1.4.3)", "0.5.7.10", "Terraria / tModLoader 1.4.3.6", ModFileCategory.Old, "0.5.7.10", "1.4.3.6 sunucuları için arşivlenmiş sürüm.", "Eski dünya kayıtları için uyumluluk.", false, 4)
            ],
            [new(null, "tModLoader", "https://www.tmodloader.net", DependencyType.Required, "Magic Storage tModLoader gerektirir.")],
            []),

        // === WORLD OF WARCRAFT (3 real addons) ===
        new(
            "world-of-warcraft", "raids", "dbm-core",
            "Deadly Boss Mods (DBM)",
            "MysticalOS & DBM Team",
            "https://www.curseforge.com/wow/addons/deadly-boss-mods", "CurseForge",
            "World of Warcraft baskın ve zindan boss mekanikleri için zamanlayıcı, sesli uyarı ve tehlike göstergeleri.",
            "- Gerçek zamanlı boss yetenek sayaçları ve uyarı sesleri\n- Retail, Classic Era ve Progression sürümleriyle uyumlu modüler yapı\n- Baskın liderleri için pull ve mola zamanlayıcıları",
            "Paketi World of Warcraft/_retail_/Interface/AddOns klasörüne çıkarın veya CurseForge masaüstü uygulaması ile kurun.",
            420000000, 112000000, 1450000,
            ["online", "mmorpg", "raids"],
            ["Retail 12.x", "Classic Era"],
            [
                new("DBM-Core 12.1.15 (Retail)", "12.1.15", "WoW Retail 12.x", ModFileCategory.Main, "12.1.15", "Güncel baskın ve Mythic+ zamanlayıcı paketi.", "Yeni sezon boss uyarıları ve yerelleştirme iyileştirmeleri.", true, 1),
                new("DBM-Core 12.0.0", "12.0.0", "WoW Retail 12.0", ModFileCategory.Old, "12.0.0", "Büyük genişleme geçişi API güncellemesi.", "Yeni genişleme arayüz uyumluluğu ve eski seçenek temizliği.", false, 2),
                new("DBM-Core 11.1.20 (Önceki Sezon)", "11.1.20", "WoW Retail 11.1", ModFileCategory.Old, "11.1.20", "Önceki yama dönemi kararlı sürümü.", "Baskın karşılaşması ses ve zamanlayıcı düzeltmeleri.", false, 4)
            ],
            [],
            []),

        new(
            "world-of-warcraft", "combat", "details-damage-meter",
            "Details! Damage Meter",
            "Tercioo",
            "https://www.curseforge.com/wow/addons/details", "CurseForge",
            "Düşük CPU tüketimli gerçek zamanlı DPS, HPS, ölüm günlüğü ve savaş analiz eklentisi.",
            "- Ayrıntılı hasar, iyileştirme, kesinti ve ölüm zaman çizelgesi\n- Düşük bellek/CPU kullanımı ve eklenti desteği\n- Grup içi donanım ve yetenek inceleme araçları",
            "Interface/AddOns klasörüne çıkarın; oyun içinde /details komutu ile pencereyi yapılandırın.",
            285000000, 89000000, 980000,
            ["online", "mmorpg", "ui"],
            ["Retail 12.x", "Classic Era"],
            [
                new("Details.20261210.15472.172", "20261210.15472.172", "WoW Retail 12.x", ModFileCategory.Main, "20261210.15472", "Güncel savaş analizi ve arayüz modernizasyon yapısı.", "Performans izleme ince ayarları ve pencere hata düzeltmeleri.", true, 1),
                new("Details.20260217.14600.169", "20260217.14600.169", "WoW Retail 12.0", ModFileCategory.Old, "20260217.14600", "2026 başı kararlı derleme arşivi.", "Hasar dökümü penceresi iyileştirmeleri.", false, 2),
                new("Details.20251010.13800.166", "20251010.13800.166", "WoW Retail 11.x / 12.0 Prep", ModFileCategory.Old, "20251010.13800", "Window 2.0 çerçevesi ilk sürümü.", "Yeni API hazırlık ve bellek optimizasyonu.", false, 3)
            ],
            [],
            []),

        new(
            "world-of-warcraft", "ui", "weakauras",
            "WeakAuras",
            "The WeakAuras Team",
            "https://www.curseforge.com/wow/addons/weakauras-2", "CurseForge / Wago.io",
            "Güçlendirmeler, bekleme süreleri ve savaş olayları için sonsuz özelleştirilebilir ekran uyarı çerçevesi.",
            "- Sınıf kaynakları, proc ve yetenek bekleme süresi takibi\n- Wago.io dizgeleriyle tek tıkla topluluk paketi içe aktarma\n- Retail ve Classic için ayrı bakım dalları",
            "Interface/AddOns altına kurun ve /wa komutu ile arayüzü açın.",
            310000000, 94000000, 1120000,
            ["online", "mmorpg", "ui"],
            ["Retail 12.x", "Classic Era"],
            [
                new("WeakAuras 5.21.2 (Retail)", "5.21.2", "WoW Retail 12.x", ModFileCategory.Main, "5.21.2", "Güncel tetikleyici ve performans optimizasyonlu sürüm.", "Genişletilmiş uyarı düzeni ve istemci geçiş uyarlaması.", true, 1),
                new("WeakAuras 5.20.5", "5.20.5", "WoW Retail 11.x / Prep", ModFileCategory.Old, "5.20.5", "Modüler tetikleyici iyileştirmeleri içeren arşiv.", "Özel seçenek optimizasyonları.", false, 2),
                new("WeakAuras 3.7.5-classic", "3.7.5-classic", "WoW Classic Era", ModFileCategory.Optional, "3.7.5-classic", "Classic Era sunucuları için özel dal.", "Classic API uyumluluk düzeltmeleri.", false, 3)
            ],
            [],
            []),

        // === LETHAL COMPANY (3 real mods) ===
        new(
            "lethal-company", "frameworks", "lc-bepinexpack",
            "BepInExPack (Lethal Company)",
            "BepInEx Team",
            "https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/", "Thunderstore",
            "Lethal Company modlarının tamamına yakını için gereken Unity plugin enjektörü ve mod yükleyici.",
            "- Unity Mono/IL2CPP eklenti yükleme altyapısı\n- MoreCompany, LethalLib ve tüm eşli oyun modlarının ön koşulu\n- Thunderstore Mod Manager ve r2modman ile tam uyum",
            "BepInExPack içeriğini Lethal Company.exe'nin bulunduğu oyun ana dizinine çıkarın.",
            24500000, 13800000, 195000,
            ["online", "coop", "multiplayer"],
            ["v69", "v64", "v56"],
            [
                new("BepInExPack 5.4.2100", "5.4.2100", "Lethal Company v56 – v69+", ModFileCategory.Main, "5.4.2100", "Güncel Thunderstore standart yükleyici paketi.", "Önceden yapılandırılmış Lethal Company giriş noktası ve loglama.", true, 1),
                new("BepInExPack 5.4.2000", "5.4.2000", "Lethal Company Legacy", ModFileCategory.Old, "5.4.2000", "Eski sürüm arşiv paketi.", "İlk kararlı BepInEx yapılandırması.", false, 4)
            ],
            [],
            []),

        new(
            "lethal-company", "coop", "morecompany",
            "MoreCompany",
            "notnotnotswipez",
            "https://thunderstore.io/c/lethal-company/p/notnotnotswipez/MoreCompany/", "Thunderstore",
            "Lethal Company lobi oyuncu sınırını 4 kişiden 8+ oyuncuya çıkaran ve kozmetik ekleyen popüler eşli oyun modu.",
            "- 4 kişilik lobi sınırını genişletir\n- Oyuncular arası senkronize kozmetik şapka ve aksesuarlar\n- Çok oyunculu oturumda tüm oyuncuların kurması önerilir",
            "BepInEx kurduktan sonra MoreCompany.dll dosyasını BepInEx/plugins klasörüne koyun.",
            19800000, 11200000, 284000,
            ["online", "coop", "multiplayer"],
            ["v69", "v64", "v56"],
            [
                new("MoreCompany 1.11.0", "1.11.0", "Lethal Company v64 / v69+", ModFileCategory.Main, "1.11.0", "Güncel lobi ve kozmetik senkronizasyon sürümü.", "Güncel oyun yaması ağ senkronizasyonu ve kozmetik düzeltmeleri.", true, 1),
                new("MoreCompany 1.9.2", "1.9.2", "Lethal Company v56", ModFileCategory.Old, "1.9.2", "v56 dönemi kararlı çok oyunculu sürüm.", "HUD oyuncu kartı hizalama düzeltmesi.", false, 2),
                new("MoreCompany 1.8.1", "1.8.1", "Lethal Company v50", ModFileCategory.Old, "1.8.1", "Eski sürüm lobileri için arşiv.", "Lobi kodu birleşme kararlılığı.", false, 4)
            ],
            [new("lc-bepinexpack", "BepInExPack", "https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/", DependencyType.Required, "MoreCompany BepInEx üzerinden yüklenir.")],
            [new("BiggerLobby", "Aynı anda iki farklı lobi boyutu modu kullanılmamalıdır.")]),

        new(
            "lethal-company", "content", "lethallib",
            "LethalLib",
            "Evaisa",
            "https://thunderstore.io/c/lethal-company/p/Evaisa/LethalLib/", "Thunderstore",
            "Özel hurda, mağaza eşyası, ay ve düşman ekleyen içerik modları için temel geliştirici kütüphanesi.",
            "- Özel eşya, düşman ve mağaza kaydı API'si\n- Yüzlerce içerik modunun ortak bağımlılığı\n- Eşli oyun ağ nesnesi prefab kaydı",
            "BepInEx/plugins dizinine yerleştirin; içerik modlarıyla otomatik çalışır.",
            16400000, 9100000, 142000,
            ["online", "coop", "horror"],
            ["v69", "v64", "v56"],
            [
                new("LethalLib 0.16.2", "0.16.2", "Lethal Company v64 / v69+", ModFileCategory.Main, "0.16.2", "Güncel özel eşya ve düşman kayıt API'si.", "Yeni içerik kancaları ve ağ prefab doğrulaması.", true, 1),
                new("LethalLib 0.15.1", "0.15.1", "Lethal Company v56", ModFileCategory.Old, "0.15.1", "v56 dönemi kararlı API.", "Mağaza eşyası fiyatlandırma düzeltmesi.", false, 3),
                new("LethalLib 0.14.2", "0.14.2", "Lethal Company v50", ModFileCategory.Old, "0.14.2", "Eski mod paketleri için arşiv.", "Özel harita/ay kayıt iyileştirmesi.", false, 4)
            ],
            [new("lc-bepinexpack", "BepInExPack", "https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/", DependencyType.Required, "LethalLib için BepInExPack zorunludur.")],
            []),

        // === VALHEIM (3 real mods) ===
        new(
            "valheim", "frameworks", "valheim-bepinexpack",
            "BepInExPack Valheim",
            "denikson, Azumatt, Vapok",
            "https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/", "Thunderstore / Nexus Mods",
            "Valheim istemci ve özel sunucularında Unity modlarının çalışmasını sağlayan çekirdek paket.",
            "- İstemci ve dedicated server (Linux/Windows) uyumu\n- Jotunn ve tüm Valheim modlarının temel gereksinimi\n- Otomatik güncel yapılandırma",
            "BepInExPack_Valheim içeriğini valheim.exe'nin bulunduğu ana klasöre çıkarın.",
            15900000, 8400000, 168000,
            ["online", "coop", "survival"],
            ["0.219.16", "0.217.46"],
            [
                new("BepInExPack Valheim 5.4.2333", "5.4.2333", "Valheim 0.219.16+", ModFileCategory.Main, "5.4.2333", "Bog Witch ve güncel yamalarla uyumlu paket.", "Güncel Unity engine giriş noktası ve sunucu başlatma betikleri.", true, 1),
                new("BepInExPack Valheim 5.4.2202", "5.4.2202", "Valheim 0.217.46", ModFileCategory.Old, "5.4.2202", "Ashlands öncesi/erken dönem kararlı arşiv.", "Mono runtime bellek kararlılık düzeltmesi.", false, 3),
                new("BepInExPack Valheim 5.4.2105", "5.4.2105", "Valheim Legacy", ModFileCategory.Old, "5.4.2105", "Eski sunucu yedekleri için arşiv.", "Klasik Valheim başlatıcı desteği.", false, 5)
            ],
            [],
            []),

        new(
            "valheim", "frameworks", "jotunn-valheim",
            "Jotunn (The Valheim Library)",
            "ValheimModding Team",
            "https://www.nexusmods.com/valheim/mods/1138", "Nexus Mods / Thunderstore",
            "Valheim mod geliştiricileri için eşya, yapı parçası, durum etkisi ve ağ senkronizasyon kütüphanesi.",
            "- Çok oyunculu senkronize özel eşya ve yapı tarifleri\n- Çakışmasız parça/mob kayıt yöneticileri\n- Düzenli semantik sürüm geçmişi",
            "BepInExPack Valheim kurduktan sonra BepInEx/plugins klasörüne ekleyin.",
            11200000, 5900000, 134000,
            ["online", "coop", "survival"],
            ["0.219.16", "0.217.46"],
            [
                new("Jotunn v2.30.1", "2.30.1", "Valheim 0.219.16+", ModFileCategory.Main, "2.30.1", "Güncel Valheim API ve ağ senkronizasyon paketi.", "Yeni parça/tarif yöneticisi ve RPC optimizasyonu.", true, 1),
                new("Jotunn v2.23.2", "2.23.2", "Valheim 0.217.46", ModFileCategory.Old, "2.23.2", "Önceki büyük güncelleme uyumlu sürüm.", "Ashlands içerik kancaları eklendi.", false, 3),
                new("Jotunn v2.20.0", "2.20.0", "Valheim 0.217.x", ModFileCategory.Old, "2.20.0", "Eski mod paketleri için kararlı arşiv.", "Özel durum efekti ve yerelleştirme düzeltmeleri.", false, 4)
            ],
            [new("valheim-bepinexpack", "BepInExPack Valheim", "https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/", DependencyType.Required, "Jotunn BepInEx üzerinden yüklenir.")],
            []),

        new(
            "valheim", "qol", "valheim-plus",
            "Valheim Plus (Grantapher Continuation)",
            "nxqd / Grantapher",
            "https://www.nexusmods.com/valheim/mods/2323", "Nexus Mods / Thunderstore",
            "İnşaat hassasiyeti, dayanıklılık, sandık alanı, sunucu senkronizasyonu ve yaşam kalitesi ayarları paketi.",
            "- Gelişmiş inşaat döndürme/yerleştirme modu\n- Sunucu tarafı yapılandırma zorlama ve sandıktan üretim\n- Grantapher tarafından güncel yamalar için sürdürülen dal",
            "BepInEx/plugins klasörüne ekleyin; valheim_plus.cfg üzerinden dilediğiniz özellikleri açıp kapatın.",
            9800000, 5200000, 215000,
            ["online", "coop", "viking"],
            ["0.219.16", "0.217.46"],
            [
                new("Valheim Plus 10.4.0.0", "10.4.0.0", "Valheim 0.219.16+", ModFileCategory.Main, "10.4.0.0", "Grantapher güncel devam sürümü.", "Güncel yama yapılandırma senkronizasyonu ve inşaat düzeltmeleri.", true, 1),
                new("Valheim Plus 9.11.0.0", "9.11.0.0", "Valheim 0.217.46", ModFileCategory.Old, "9.11.0.0", "Önceki kararlı sunucu sürümü.", "Sandıktan otomatik üretim performans iyileştirmesi.", false, 3)
            ],
            [new("valheim-bepinexpack", "BepInExPack Valheim", "https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/", DependencyType.Required, "BepInEx gerektirir.")],
            []),

        // === PALWORLD (2 real mods) ===
        new(
            "palworld", "frameworks", "palworld-ue4ss",
            "RE-UE4SS (UE4SS for Palworld)",
            "UE4SS-RE Team",
            "https://www.nexusmods.com/palworld/mods/95", "GitHub / Nexus Mods",
            "Palworld'de Lua ve Blueprint tabanlı modları çalıştıran Unreal Engine 4/5 script sistemi.",
            "- Lua & Blueprint mod yükleyici ve canlı nesne inceleyici\n- Modern dwmapi.dll + izole ue4ss alt klasör yapısı\n- Tek oyunculu ve özel sunucu desteği",
            "Dosyaları Palworld/Pal/Binaries/Win64 klasörüne çıkarın; ue4ss/Mods altında modları etkinleştirin.",
            8600000, 4700000, 128000,
            ["online", "coop", "survival"],
            ["0.4.x", "0.3.x"],
            [
                new("RE-UE4SS v4.0.0", "4.0.0", "Palworld 0.4.x", ModFileCategory.Main, "4.0.0", "FText ve büyük yama çökme düzeltmeli güncel sürüm.", "Yeni Unreal Engine imza tarayıcısı ve izole ue4ss dizini.", true, 1),
                new("RE-UE4SS v3.0.1", "3.0.1", "Palworld 0.3.x", ModFileCategory.Old, "3.0.1", "Önceki büyük güncelleme için kararlı yapı.", "Çok oyunculu sunucu kararlılık düzeltmesi.", false, 2),
                new("RE-UE4SS v3.0.0", "3.0.0", "Palworld Erken Sürüm", ModFileCategory.Old, "3.0.0", "İlk yaygın Palworld Lua/BP sürümü.", "Blueprint mod yükleme desteği.", false, 4)
            ],
            [],
            []),

        new(
            "palworld", "qol", "palworld-map-unlocker",
            "Map Unlocker",
            "Yakuzadeso",
            "https://www.nexusmods.com/palworld/mods/16", "Nexus Mods",
            "Palworld haritasındaki sisi tamamen kaldırarak keşif ve hızlı seyahat planlamasını kolaylaştırır.",
            "- Yeni kayıtlarda ve eşli oyunlarda tam harita görünürlüğü\n- UE4SS ile hafızaya minimum yük bindiren temiz yapı",
            "RE-UE4SS kurduktan sonra mod klasörünü Win64/ue4ss/Mods dizinine kopyalayın.",
            3400000, 1950000, 64000,
            ["online", "coop", "creature"],
            ["0.4.x", "0.3.x"],
            [
                new("Map Unlocker v1.4.0", "1.4.0", "Palworld 0.4.x", ModFileCategory.Main, "1.4.0", "Yeni ada ve bölgeleri kapsayan güncel harita açıcı.", "Feybreak/yeni bölge koordinatları eklendi.", true, 1),
                new("Map Unlocker v1.2.1", "1.2.1", "Palworld 0.3.x", ModFileCategory.Old, "1.2.1", "Sakurajima güncellemesi uyumlu sürüm.", "Harita sis dokusu yenileme düzeltmesi.", false, 3),
                new("Map Unlocker v1.0.0", "1.0.0", "Palworld 0.1.x", ModFileCategory.Old, "1.0.0", "İlk çıkış sürümü arşivi.", "Temel harita açma işlevi.", false, 5)
            ],
            [new("palworld-ue4ss", "RE-UE4SS (UE4SS for Palworld)", "https://www.nexusmods.com/palworld/mods/95", DependencyType.Required, "Lua scripti için UE4SS gereklidir.")],
            []),

        // === EURO TRUCK SIMULATOR 2 (2 real mods) ===
        new(
            "ets2", "maps", "promods-europe",
            "ProMods Europe",
            "ProMods Team",
            "https://promods.net", "ProMods.net",
            "ETS2 Avrupa haritasını onlarca yeni ülke, şehir ve gerçekçi kavşaklarla devasa boyutta genişletir.",
            "- Almanya, Fransa, Romanya ve Balkanlar'da kapsamlı yol yenilemeleri\n- Convoy ve TruckersMP ProMods sunucularıyla uyumlu sürümler\n- Resmi DLC haritalarıyla kusursuz entegrasyon",
            "ProMods.net üzerinden def dosyasını oluşturup tüm .scs dosyalarını Belgelerim/Euro Truck Simulator 2/mod klasörüne koyun.",
            31500000, 14800000, 410000,
            ["online", "convoy", "maps"],
            ["1.53", "1.52", "1.50"],
            [
                new("ProMods Europe v2.73a", "2.73a", "ETS2 1.53", ModFileCategory.Main, "2.73a", "Yunanistan DLC entegrasyonu ve güncel 1.53 uyumlu sürüm.", "Almanya/Romanya birleşme hataları ve Convoy uyumluluğu düzeltildi.", true, 1),
                new("ProMods Europe v2.72", "2.72", "ETS2 1.52", ModFileCategory.Old, "2.72", "Tiflis ve Gori gibi Gürcistan şehirlerini ekleyen 1.52 sürümü.", "Yeni Kafkasya yol ağı ve kavşak tasarımları.", false, 2),
                new("ProMods Europe v2.70", "2.70", "ETS2 1.50", ModFileCategory.Old, "2.70", "1.50 sürümü için arşivlenmiş yapı.", "1.50 gölgelendirme ve yol dokusu uyarlaması.", false, 4)
            ],
            [],
            [new("Eksik Harita DLC'leri", "ProMods Europe tüm resmi ETS2 harita DLC'lerini gerektirir.")]),

        new(
            "ets2", "accessories", "sisls-mega-pack",
            "SiSL's Mega Pack",
            "SiSL",
            "https://steamcommunity.com/sharedfiles/filedetails/?id=645553604", "Steam Workshop",
            "Çekici kabininizi 400'den fazla eşya, navigasyon ekranı, bayrak ve yolcu figürüyle kişiselleştirir.",
            "- Tüm standart ve modlu çekici kabinleriyle geniş uyum\n- Convoy modunda güvenli kullanım\n- Hafif performans ayak izi",
            "Steam Atölyesi üzerinden abone olun veya .scs paketini Mod Yöneticisi'nden etkinleştirin.",
            14200000, 7600000, 295000,
            ["simulation", "convoy"],
            ["1.53", "1.52", "1.50"],
            [
                new("SiSL's Mega Pack v3.4", "3.4", "ETS2 1.52 – 1.53+", ModFileCategory.Main, "3.4", "Yeni nesil çekici kabin yuvalarıyla uyumlu güncel paket.", "Yeni iç mekân aksesuarları ve doku keskinleştirmesi.", true, 1),
                new("SiSL's Mega Pack v3.3", "3.3", "ETS2 1.50", ModFileCategory.Old, "3.3", "1.50 dönemi kararlı sürüm arşivi.", "Yeni ülke bayrakları ve kabin ışıkları eklendi.", false, 3),
                new("SiSL's Mega Pack v3.1", "3.1", "ETS2 1.48+", ModFileCategory.Old, "3.1", "Eski sürüm arşiv paketi.", "Kabin fizik sallanma iyileştirmesi.", false, 5)
            ],
            [],
            []),

        // === HOGWARTS LEGACY (2 real mods) ===
        new(
            "hogwarts-legacy", "frameworks", "blueprint-apparate-modloader",
            "Blueprint Apparate Modloader",
            "Narknon",
            "https://www.nexusmods.com/hogwartslegacy/mods/56", "Nexus Mods",
            "Hogwarts Legacy'de özel büyü, arayüz ve oynanış blueprint modlarını oyun içi F8 menüsüyle yükler.",
            "- DLL kancası gerektirmeden temiz Blueprint mod yükleme\n- F8 kısayolu ile oyun içi mod adı ekleme ve yönetme\n- Çoğu hikâye ve kozmetik modunun temel aracı",
            "Phoenix/Content/Paks/~mods klasörüne çıkarın; oyun içinde F8 tuşuna basıp yüklemek istediğiniz modun adını girin.",
            6800000, 3900000, 118000,
            ["story", "magic", "rpg"],
            ["Build 1327572", "Build 1140773"],
            [
                new("Blueprint Apparate Modloader v1.2.4", "1.2.4", "Hogwarts Legacy Güncel", ModFileCategory.Main, "1.2.4", "Güncel yama sonrası kararlı F8 mod yükleyici.", "Kayıtlı mod listesi kalıcılığı ve arayüz düzeltmesi.", true, 1),
                new("Blueprint Apparate Modloader v1.2.0", "1.2.0", "Hogwarts Legacy 2024", ModFileCategory.Old, "1.2.0", "Önceki kararlı sürüm arşivi.", "Çoklu blueprint paketi yükleme hızlandırması.", false, 3),
                new("Blueprint Apparate Modloader v1.1.0", "1.1.0", "Hogwarts Legacy 2023", ModFileCategory.Old, "1.1.0", "İlk yaygın topluluk sürümü.", "Temel F8 yükleme konsolu.", false, 5)
            ],
            [],
            []),

        new(
            "hogwarts-legacy", "performance", "ascendio-fps-hotfix",
            "Ascendio (FPS & Stutter Hotfix)",
            "Seifu",
            "https://www.nexusmods.com/hogwartslegacy/mods/69", "Nexus Mods",
            "Unreal Engine INI bellek ve doku akışı parametrelerini optimize ederek takılmaları azaltır ve FPS'i dengeler.",
            "- Hogwarts ve Hogsmeade'deki mikro takılmaları azaltır\n- Farklı VRAM boyutlarına göre yapılandırma profilleri\n- Kayıt dosyalarına tamamen zararsız",
            "Sistem VRAM miktarınıza uygun Engine.ini yapılandırmasını AppData/Local/Hogwarts Legacy/Saved/Config/WindowsNoEditor dizinine uygulayın.",
            5900000, 3400000, 146000,
            ["story", "performance", "rpg"],
            ["Build 1327572", "Build 1140773"],
            [
                new("Ascendio III (v3.1)", "3.1", "Hogwarts Legacy Güncel", ModFileCategory.Main, "3.1", "Güncel VRAM ve shader önbellek profili.", "Ray Tracing açıkken oluşan kare süresi dalgalanmaları azaltıldı.", true, 1),
                new("Ascendio II (v3.0)", "3.0", "Hogwarts Legacy 2024", ModFileCategory.Old, "3.0", "Otomatik kurulum sihirbazlı büyük sürüm.", "8 GB / 12 GB+ VRAM profilleri ayrıştırıldı.", false, 2),
                new("Ascendio v2.1", "2.1", "Hogwarts Legacy 2023", ModFileCategory.Old, "2.1", "Çıkış dönemi efsanevi optimizasyon yaması.", "İlk doku akışı (texture streaming) düzeltmeleri.", false, 4)
            ],
            [],
            []),

        // === STARFIELD (3 real mods) ===
        new(
            "starfield", "frameworks", "sfse",
            "SFSE (Starfield Script Extender)",
            "ianpatt, behippo, purplelunchbox",
            "https://www.nexusmods.com/starfield/mods/106", "Nexus Mods / Silverlock",
            "Starfield için gelişmiş Papyrus script fonksiyonları ve native DLL eklenti yükleme desteği.",
            "- SKSE ve F4SE ekibi tarafından geliştirilen resmi script genişletici\n- Başarım koruma, gelişmiş UI ve sistem modlarının ön koşulu\n- Her Starfield çalıştırılabilir güncellemesiyle eşleşen sürüm",
            "Dosyaları Starfield.exe yanına çıkarın ve oyunu sfse_loader.exe ile başlatın.",
            12400000, 6700000, 210000,
            ["story", "sci-fi", "rpg"],
            ["1.14.74", "1.14.70", "1.12.32"],
            [
                new("SFSE v0.2.15", "0.2.15", "Starfield 1.14.70+", ModFileCategory.Main, "0.2.15", "Güncel oyun sürümü ve kod imzası iyileştirmeli paket.", "Yanlış antivirüs uyarılarını azaltan imza güncellemesi ve adres eşlemeleri.", true, 1),
                new("SFSE v0.2.12", "0.2.12", "Starfield 1.12.32", ModFileCategory.Old, "0.2.12", "Creation Kit / Shattered Space öncesi kararlı yapı.", "1.12.32 plugin yükleyici desteği.", false, 3),
                new("SFSE v0.2.6", "0.2.6", "Starfield 1.10.31", ModFileCategory.Old, "0.2.6", "Eski kayıtlar için arşivlenmiş sürüm.", "Erken dönem Papyrus kancaları.", false, 5)
            ],
            [],
            [new("Uyumsuz Starfield.exe", "SFSE sürümü oyun çalıştırılabilir sürümüyle birebir eşleşmelidir.")]),

        new(
            "starfield", "ui", "starui-inventory",
            "StarUI Inventory",
            "m8r984f2",
            "https://www.nexusmods.com/starfield/mods/773", "Nexus Mods",
            "Starfield envanter, konteyner ve ticaret ekranlarını PC dostu, sütunlu ve aranabilir bir tabloya dönüştürür.",
            "- Ağırlık/değer oranı, DPS, cephane tipi sütunları\n- Kategori ikonları, toplu sat/taşı ve hızlı arama\n- Kayıt dosyasına zararsız SWF arayüz paketi",
            "Data/Interface klasörüne çıkarın ve StarfieldCustom.ini içinde bInvalidateOlderFiles=1 ayarını etkinleştirin.",
            10600000, 5800000, 265000,
            ["story", "qol", "rpg"],
            ["1.14.74", "1.14.70", "1.12.32"],
            [
                new("StarUI Inventory v2.5.2", "2.5.2", "Starfield 1.12 – 1.14+", ModFileCategory.Main, "2.5.2", "Güncel envanter tablosu ve kategori simgeleri.", "Konteyner aktarım hızı ve özel sütun iyileştirmesi.", true, 1),
                new("StarUI Inventory v2.4.0", "2.4.0", "Starfield 1.10", ModFileCategory.Old, "2.4.0", "Önceki kararlı arayüz sürümü.", "Silah DPS ve değer/ağırlık hesaplaması eklendi.", false, 3),
                new("StarUI Inventory v2.1.0", "2.1.0", "Starfield 1.7 – 1.8", ModFileCategory.Old, "2.1.0", "İlk yaygın sürüm arşivi.", "Toplu eşya transferi eklendi.", false, 5)
            ],
            [],
            []),

        new(
            "starfield", "patches", "starfield-community-patch",
            "Starfield Community Patch (SFCP)",
            "Starfield Community Patch Team",
            "https://www.nexusmods.com/starfield/mods/1", "Nexus Mods / starfieldpatch.dev",
            "Starfield'daki görev tıkanmaları, eksik nesne yerleşimleri, yazım ve mantık hatalarını düzelten açık kaynaklı yama.",
            "- Yüzlerce topluluk katkılı görev ve eşya onarımı\n- Resmi yamalarla çakışmaması için düzenli geri alma/senkronizasyon\n- Hikâye akışını bozmayan vanilya uyumlu düzeltmeler",
            "StarfieldCommunityPatch.esm dosyasını yükleme sıranızın en üstüne yerleştirin.",
            7900000, 4300000, 154000,
            ["story", "sci-fi", "rpg"],
            ["1.14.74", "1.14.70", "1.12.32"],
            [
                new("SFCP v1.0.2", "1.0.2", "Starfield 1.14.x", ModFileCategory.Main, "1.0.2", "Shattered Space sonrası güncel hata düzeltme sürümü.", "Resmi 1.14 yamasıyla çözülen kayıtlar ayıklandı, yeni görev düzeltmeleri eklendi.", true, 1),
                new("SFCP v1.0.0", "1.0.0", "Starfield 1.12.x", ModFileCategory.Old, "1.0.0", "İlk tam 1.0 kilometre taşı sürümü.", "500+ doğrulanmış görev ve perk hatası onarıldı.", false, 2),
                new("SFCP v0.1.0", "0.1.0", "Starfield 1.7.x", ModFileCategory.Old, "0.1.0", "İlk topluluk yaması arşivi.", "Temel diyalog ve gemi kayıt hataları giderildi.", false, 5)
            ],
            [],
            []),

        // === MONSTER HUNTER: WORLD (3 real mods) ===
        new(
            "monster-hunter-world", "frameworks", "strackers-loader",
            "Stracker's Loader",
            "Strackeror",
            "https://www.nexusmods.com/monsterhunterworld/mods/1982", "Nexus Mods",
            "Monster Hunter: World'de özel ekipman, görev, ses ve eklenti modlarını yüklemek için zorunlu çekirdek.",
            "- nativePC ve DLL eklenti yükleme desteği\n- Iceborne 15.20 son yamasıyla tam uyumlu\n- HunterPie ve Performance Booster ile birlikte çalışır",
            "loader.dll ve loader-config.json dosyalarını MonsterHunterWorld.exe yanına kopyalayın.",
            13800000, 7200000, 218000,
            ["online", "coop", "action"],
            ["15.20", "15.11"],
            [
                new("Stracker's Loader v3.0.1", "3.0.1", "MHW Iceborne 15.20", ModFileCategory.Main, "3.0.1", "Son Iceborne yaması için güncel yükleyici.", "Bellek kancası kararlılığı ve CRC doğrulama iyileştirmesi.", true, 1),
                new("Stracker's Loader v2.6.1", "2.6.1", "MHW Iceborne 15.11", ModFileCategory.Old, "2.6.1", "15.11 dönemi kararlı sürüm arşivi.", "Özel görev yükleme hatası giderildi.", false, 3),
                new("Stracker's Loader v2.5.0", "2.5.0", "MHW Iceborne 15.01", ModFileCategory.Old, "2.5.0", "Eski sürüm arşiv paketi.", "İlk 15.x Iceborne uyumluluğu.", false, 5)
            ],
            [],
            []),

        new(
            "monster-hunter-world", "performance", "mhw-performance-booster",
            "Performance Booster & Plugin Extender",
            "AsteriskAmpersand",
            "https://www.nexusmods.com/monsterhunterworld/mods/3473", "Nexus Mods",
            "MHW içindeki gereksiz anti-tamper/CRC döngülerini bypass ederek CPU kullanımını düşürür ve FPS artırır.",
            "- İşlemci yükünü ve sahne yükleme sürelerini azaltır\n- Stracker's Loader eklentileri için temel bellek yamaları sağlar",
            "Stracker's Loader kurduktan sonra nativePC/plugins klasörüne ekleyin.",
            9100000, 4900000, 174000,
            ["online", "action", "hunter"],
            ["15.20", "15.11"],
            [
                new("Performance Booster v2.0.5", "2.0.5", "MHW Iceborne 15.20", ModFileCategory.Main, "2.0.5", "Güncel 15.20 sürümü için CPU optimizasyon eklentisi.", "15.20 adres eşlemeleri ve alt thread hızlandırması.", true, 1),
                new("Performance Booster v1.9.1", "1.9.1", "MHW Iceborne 15.11", ModFileCategory.Old, "1.9.1", "15.11 uyumlu kararlı arşiv.", "Düşük çekirdekli işlemcilerde takılma azaltma.", false, 3),
                new("Performance Booster v1.7.0", "1.7.0", "MHW Iceborne 15.01", ModFileCategory.Old, "1.7.0", "Önceki sürüm arşivi.", "İlk CRC döngü optimizasyonu.", false, 5)
            ],
            [new("strackers-loader", "Stracker's Loader", "https://www.nexusmods.com/monsterhunterworld/mods/1982", DependencyType.Required, "Eklenti Stracker's Loader üzerinden yüklenir.")],
            []),

        new(
            "monster-hunter-world", "ui", "hunterpie",
            "HunterPie (Overlay & Tracker)",
            "Haato",
            "https://www.hunterpie.com", "HunterPie.com / GitHub / Nexus",
            "Monster Hunter: World için şık arayüz katmanı: canavar HP çubukları, grup hasar sayacı ve durum zamanlayıcıları.",
            "- Canavar parça kırılma eşikleri ve zayıflık göstergesi\n- Çok oyunculu avlarda gerçek zamanlı DPS grafiği\n- Discord Rich Presence ve özelleştirilebilir tema",
            "Stracker's Loader kurduktan sonra HunterPie v2 uygulamasını çalıştırıp oyunu başlatın.",
            7400000, 4100000, 152000,
            ["online", "coop", "hunter"],
            ["15.20", "15.11"],
            [
                new("HunterPie v2.12.0", "2.12.0", "MHW 15.20 (ve Rise/Wilds)", ModFileCategory.Main, "2.12.0", "Güncel .NET tabanlı HunterPie v2 sürümü.", "Hasar grafiği iyileştirmeleri ve bellek okuma kararlılığı.", true, 1),
                new("HunterPie v2.10.4", "2.10.4", "MHW 15.20", ModFileCategory.Old, "2.10.4", "Önceki kararlı v2 sürüm arşivi.", "Av partisi senkronizasyon düzeltmeleri.", false, 3),
                new("HunterPie v2.8.1", "2.8.1", "MHW 15.11", ModFileCategory.Old, "2.8.1", "15.11 dönemi arşivi.", "Anormal durum ve buff zamanlayıcıları eklendi.", false, 4)
            ],
            [new("strackers-loader", "Stracker's Loader", "https://www.nexusmods.com/monsterhunterworld/mods/1982", DependencyType.Required, "MHW bellek kancaları için Stracker's Loader önerilir/gerekir.")],
            []),

        // === SUBNAUTICA (2 real mods) ===
        new(
            "subnautica", "frameworks", "subnautica-bepinex",
            "BepInEx Pack for Subnautica",
            "Tobey",
            "https://www.nexusmods.com/subnautica/mods/1108", "Nexus Mods / GitHub",
            "Subnautica Living Large 2.0 ve sonrası için güncel mod yükleme altyapısı.",
            "- Eski QModManager yerine geçen modern Unity mod yükleyicisi\n- Nautilus ve tüm modern Subnautica modlarının ön koşulu\n- Steam/Epic Games uyumlu kurulum",
            "Arşivi Subnautica.exe'nin bulunduğu klasöre çıkarın ve oyunu normal şekilde başlatın.",
            6200000, 3500000, 98000,
            ["story", "survival", "ocean"],
            ["Living Large 2.0", "Legacy"],
            [
                new("BepInEx Pack 5.4.22 (Tobey)", "5.4.22", "Subnautica Living Large 2.0+", ModFileCategory.Main, "5.4.22", "Güncel Subnautica sürümü için tam uyumlu paket.", "Living Large 2.0 Unity güncellemesi uyumluluk yaması.", true, 1),
                new("BepInEx Pack 5.4.21", "5.4.21", "Subnautica 2.0", ModFileCategory.Old, "5.4.21", "2.0 geçiş dönemi kararlı sürümü.", "İlk BepInEx Tobey paketi.", false, 3)
            ],
            [],
            [new("QModManager 4", "Living Large 2.0+ sürümünde eski QModManager yerine BepInEx kullanılmalıdır.")]),

        new(
            "subnautica", "frameworks", "subnautica-nautilus",
            "Nautilus (Subnautica Modding Library)",
            "SubnauticaModding Team",
            "https://www.nexusmods.com/subnautica/mods/1262", "Nexus Mods / GitHub",
            "SMLHelper'ın halefi olan, Subnautica modlarının özel eşya, menü ve tarif eklemesini sağlayan çekirdek kütüphane.",
            "- Modern Living Large 2.0 API'si ve oyun içi mod seçenekleri menüsü\n- Özel üretim tarifleri, biyomlar ve araç yükseltme desteği\n- Açık kaynaklı topluluk bakımı",
            "BepInEx Pack for Subnautica kurduktan sonra BepInEx/plugins klasörüne ekleyin.",
            5400000, 3100000, 86000,
            ["story", "survival", "ocean"],
            ["Living Large 2.0", "Legacy"],
            [
                new("Nautilus 1.0.0-pre.38", "1.0.0-pre.38", "Subnautica Living Large 2.0+", ModFileCategory.Main, "1.0.0-pre.38", "Güncel yaşam kalitesi ve içerik modları için ana kütüphane.", "Özel ses ve eşya simgesi önbellekleme iyileştirmesi.", true, 1),
                new("Nautilus 1.0.0-pre.30", "1.0.0-pre.30", "Subnautica 2.0", ModFileCategory.Old, "1.0.0-pre.30", "Önceki yaygın sürüm arşivi.", "Mod ayarları menüsü kararlılık düzeltmesi.", false, 3),
                new("Nautilus 1.0.0-pre.20", "1.0.0-pre.20", "Subnautica 2.0", ModFileCategory.Old, "1.0.0-pre.20", "Erken 2.0 geçiş sürümü arşivi.", "SMLHelper'dan göç araçları.", false, 5)
            ],
            [new("subnautica-bepinex", "BepInEx Pack for Subnautica", "https://www.nexusmods.com/subnautica/mods/1108", DependencyType.Required, "Nautilus BepInEx üzerinden yüklenir.")],
            []),

        // === KINGDOM COME: DELIVERANCE (2 real mods) ===
        new(
            "kingdom-come-deliverance", "qol", "kcd-unlimited-saving",
            "Unlimited Saving",
            "EddieShoe",
            "https://www.nexusmods.com/kingdomcomedeliverance/mods/1", "Nexus Mods",
            "Saviour Schnapps iksiri tüketmeden Esc menüsünden veya F5 ile istediğiniz zaman kayıt almanızı sağlar.",
            "- Hikâye ilerlemesinde kayıp yaşamadan özgür kayıt alma\n- F5 hızlı kayıt desteği ve 1.9.6 son yamasıyla tam uyum\n- Mevcut kayıt dosyalarına güvenle eklenebilir",
            "Paketi KingdomComeDeliverance/Mods klasörüne çıkarın (Mods klasörü yoksa oluşturun).",
            4800000, 2700000, 112000,
            ["story", "medieval", "rpg"],
            ["1.9.6", "1.9.4"],
            [
                new("Unlimited Saving v1.9.6", "1.9.6", "KCD 1.9.6", ModFileCategory.Main, "1.9.6", "Oyunun son resmi yamasıyla tam uyumlu sürüm.", "1.9.6 Royal Edition uyumluluğu ve F5 hızlı kayıt.", true, 1),
                new("Unlimited Saving v1.9.2", "1.9.2", "KCD 1.9.x", ModFileCategory.Old, "1.9.2", "Önceki 1.9 dönemi kararlı sürümü.", "Menü kayıt düğmesi kilidi düzeltmesi.", false, 3),
                new("Unlimited Saving v1.4.3", "1.4.3", "KCD 1.4 – 1.8", ModFileCategory.Old, "1.4.3", "Eski oyun sürümleri için arşiv.", "Saviour Schnapps tüketimini opsiyonel yapma.", false, 5)
            ],
            [],
            []),

        new(
            "kingdom-come-deliverance", "combat", "kcd-bow-dot-reticle",
            "Bow Dot Reticle",
            "Faawks",
            "https://www.nexusmods.com/kingdomcomedeliverance/mods/13", "Nexus Mods",
            "Yay çekerken kaybolan nişan noktasını görünür tutarak avcılığı ve menzilli çatışmayı kolaylaştırır.",
            "- Vanilya hissiyatını bozmayan küçük ve sade nişan noktası\n- Performansa sıfır etki (hafif user.cfg yapılandırması)\n- İstenildiğinde tek dosyayla kaldırılabilir",
            "user.cfg dosyasını oyunun ana dizinine yerleştirin veya mevcut user.cfg içine wh_pl_showfirecursor=1 satırını ekleyin.",
            3100000, 1800000, 74000,
            ["story", "medieval", "realism"],
            ["1.9.6", "1.9.4"],
            [
                new("Bow Dot Reticle v1.3.0", "1.3.0", "KCD 1.9.6+", ModFileCategory.Main, "1.3.0", "Tüm DLC ve Royal Edition sürümleriyle uyumlu güncel paket.", "Çift monitör ve yüksek DPI nişan noktası netliği.", true, 1),
                new("Bow Dot Reticle v1.2.0", "1.2.0", "KCD 1.9.4", ModFileCategory.Old, "1.2.0", "Önceki kararlı sürüm arşivi.", "user.cfg otomatik yükleme notları.", false, 3),
                new("Bow Dot Reticle v1.0.0", "1.0.0", "KCD 1.4+", ModFileCategory.Old, "1.0.0", "İlk çıkış sürümü arşivi.", "Temel yay nişan noktası ayarı.", false, 5)
            ],
            [],
            [])
    ];
}
