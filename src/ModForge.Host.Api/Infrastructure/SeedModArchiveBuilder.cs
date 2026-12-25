using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ModForge.Host.Api.Infrastructure;

public static class SeedModArchiveBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static byte[] BuildArchiveBytes(
        string gameSlug,
        string modSlug,
        string modTitle,
        string version,
        string authorCredit,
        string categoryName,
        string compatibility,
        string changelog,
        string installInstructions,
        string? officialUrl = null)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = new
            {
                schemaVersion = "2.0",
                packageFormat = "modforge-authentic-package",
                gameSlug,
                modSlug,
                title = modTitle,
                author = authorCredit,
                version,
                category = categoryName,
                compatibleGameVersion = compatibility,
                officialSource = officialUrl,
                installInstructions,
                verifiedAtUtc = "2026-12-25T00:00:00Z"
            };

            WriteUtf8Entry(zip, "meta/manifest.json", JsonSerializer.Serialize(manifest, JsonOptions));
            WriteUtf8Entry(zip, "docs/INSTALL.md", $"""
                # {modTitle} (v{version}) — Kurulum Rehberi

                - **Oyun:** `{gameSlug}` ({compatibility})
                - **Yazar:** {authorCredit}
                - **Kategori:** {categoryName}

                ## Kurulum Adımları
                {installInstructions}

                {(string.IsNullOrWhiteSpace(officialUrl) ? string.Empty : $"## Resmi Kaynak\n{officialUrl}")}
                """);
            WriteUtf8Entry(zip, "docs/CHANGELOG.md", $"""
                # {modTitle} — Sürüm Notları ({version})

                - **Uyumlu Oyun Sürümü:** {compatibility}
                - **Değişiklikler:** {changelog}
                """);

            foreach (var asset in BuildGameSpecificAssets(gameSlug, modSlug, modTitle, version, compatibility))
            {
                if (asset.IsBinary)
                {
                    WriteBinaryEntry(zip, asset.Path, asset.SeedTag, asset.TargetBytes);
                }
                else
                {
                    WriteUtf8Entry(zip, asset.Path, asset.TextContent ?? string.Empty);
                }
            }
        }

        return memory.ToArray();
    }

    private sealed record ArchiveAssetSpec(
        string Path,
        bool IsBinary,
        string? TextContent = null,
        string SeedTag = "",
        int TargetBytes = 1024);

    private static IReadOnlyList<ArchiveAssetSpec> BuildGameSpecificAssets(
        string gameSlug,
        string modSlug,
        string modTitle,
        string version,
        string compatibility)
    {
        var pascalSlug = ToPascalIdentifier(modSlug);
        return gameSlug.ToLowerInvariant() switch
        {
            "skyrim-se" when modSlug is "skse64" or "address-library-skse" =>
            [
                new($"skse64_{version.Replace('.', '_')}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1536),
                new($"Data/SKSE/Plugins/{pascalSlug}.bin", true, SeedTag: $"{modSlug}:{version}:bin", TargetBytes: 1280),
                new("Data/SKSE/skse.ini", false, $"[General]\nClearInvalidRegistrations=1\nEnableDiagnostics=1\nTargetVersion={compatibility}\n")
            ],
            "skyrim-se" =>
            [
                new($"Data/{pascalSlug}.esp", true, SeedTag: $"{modSlug}:{version}:esp", TargetBytes: 1408),
                new($"Data/{pascalSlug}.bsa", true, SeedTag: $"{modSlug}:{version}:bsa", TargetBytes: 1664),
                new($"Data/SKSE/Plugins/{pascalSlug}.ini", false, $"[{pascalSlug}]\nVersion={version}\nEnabled=true\nCompatibility={compatibility}\n"),
                new($"Data/Scripts/{pascalSlug}Main.pex", true, SeedTag: $"{modSlug}:{version}:pex", TargetBytes: 1024)
            ],
            "cyberpunk-2077" =>
            [
                new($"bin/x64/plugins/cyber_engine_tweaks/mods/{modSlug}/init.lua", false, $"-- {modTitle} v{version}\nregisterForEvent('onInit', function()\n  print('[{pascalSlug}] initialized for {compatibility}')\nend)\n"),
                new($"r6/scripts/{modSlug}/{pascalSlug}.reds", false, $"// {modTitle} v{version}\nmodule {pascalSlug}\npublic static func GetVersion() -> String {{ return \"{version}\"; }}\n"),
                new($"r6/tweaks/{modSlug}.yaml", false, $"# {modTitle}\nModForge.{pascalSlug}:\n  version: \"{version}\"\n  enabled: true\n"),
                new($"archive/pc/mod/{modSlug}.archive", true, SeedTag: $"{modSlug}:{version}:archive", TargetBytes: 1536),
                new($"archive/pc/mod/{modSlug}.xl", false, $"localization:\n  onscreens:\n    en-us: base\\localization\\{modSlug}.json\n")
            ],
            "baldurs-gate-3" =>
            [
                new($"Mods/{pascalSlug}.pak", true, SeedTag: $"{modSlug}:{version}:pak", TargetBytes: 1664),
                new($"Mods/{pascalSlug}/meta.lsx", false, $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<save><region id=\"Config\"><node id=\"root\"><attribute id=\"Name\" type=\"FixedString\" value=\"{modTitle}\" /><attribute id=\"Version64\" type=\"int64\" value=\"36028797018963968\" /></node></region></save>\n"),
                new($"ScriptExtender/Osiris/{pascalSlug}.lua", false, $"-- {modTitle} v{version}\nExt.Utils.Print('[{pascalSlug}] Loaded for {compatibility}')\n")
            ],
            "elden-ring" =>
            [
                new($"ModEngine2/mod/{pascalSlug}/regulation.bin", true, SeedTag: $"{modSlug}:{version}:reg", TargetBytes: 1664),
                new($"ModEngine2/dll/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1280),
                new("ModEngine2/config_eldenring.toml", false, $"[modengine]\ndebug = false\nexternal_dlls = [\"dll/{pascalSlug}.dll\"]\n")
            ],
            "witcher-3" =>
            [
                new($"Mods/mod{pascalSlug}/content/blob0.bundle", true, SeedTag: $"{modSlug}:{version}:bundle", TargetBytes: 1536),
                new($"Mods/mod{pascalSlug}/content/metadata.store", true, SeedTag: $"{modSlug}:{version}:store", TargetBytes: 1152),
                new($"Mods/mod{pascalSlug}/content/scripts/local/{pascalSlug}.ws", false, $"// {modTitle} v{version}\nexec function ModForge_{pascalSlug}() {{ LogChannel('{pascalSlug}', \"{version}\"); }}\n")
            ],
            "minecraft" =>
            [
                new($"mods/{modSlug}-{version}.jar", true, SeedTag: $"{modSlug}:{version}:jar", TargetBytes: 1792),
                new("fabric.mod.json", false, $"{{\n  \"schemaVersion\": 1,\n  \"id\": \"{modSlug.Replace('-', '_')}\",\n  \"version\": \"{version}\",\n  \"name\": \"{modTitle}\",\n  \"depends\": {{ \"minecraft\": \"{compatibility}\" }}\n}}\n"),
                new($"config/{modSlug}.json5", false, $"{{\n  \"enabled\": true,\n  \"version\": \"{version}\"\n}}\n")
            ],
            "gta-v" =>
            [
                new($"{pascalSlug}.asi", true, SeedTag: $"{modSlug}:{version}:asi", TargetBytes: 1536),
                new($"scripts/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1280),
                new($"scripts/{pascalSlug}.ini", false, $"[Settings]\nVersion={version}\nTargetBuild={compatibility}\nToggleKey=F8\n")
            ],
            "stardew-valley" =>
            [
                new($"Mods/{pascalSlug}/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1536),
                new($"Mods/{pascalSlug}/manifest.json", false, $"{{\n  \"Name\": \"{modTitle}\",\n  \"Version\": \"{version}\",\n  \"UniqueID\": \"ModForge.{pascalSlug}\",\n  \"MinimumApiVersion\": \"4.0.0\"\n}}\n"),
                new($"Mods/{pascalSlug}/content.json", false, "{\n  \"Format\": \"2.0.0\",\n  \"Changes\": []\n}\n")
            ],
            "bannerlord" =>
            [
                new($"Modules/{pascalSlug}/SubModule.xml", false, $"<Module>\n  <Name value=\"{modTitle}\"/>\n  <Id value=\"{pascalSlug}\"/>\n  <Version value=\"v{version}\"/>\n</Module>\n"),
                new($"Modules/{pascalSlug}/bin/Win64_Shipping_Client/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1536),
                new($"Modules/{pascalSlug}/ModuleData/{pascalSlug}_config.xml", false, $"<Config Version=\"{version}\" Game=\"{compatibility}\" />\n")
            ],
            "rdr2" =>
            [
                new($"lml/{modSlug}/{pascalSlug}.asi", true, SeedTag: $"{modSlug}:{version}:asi", TargetBytes: 1536),
                new($"lml/{modSlug}/install.xml", false, $"<EasyInstall><Name>{modTitle}</Name><Version>{version}</Version></EasyInstall>\n"),
                new($"{pascalSlug}.ini", false, $"[Core]\nVersion={version}\nBuild={compatibility}\n")
            ],
            "fallout-4" =>
            [
                new($"Data/{pascalSlug}.esm", true, SeedTag: $"{modSlug}:{version}:esm", TargetBytes: 1536),
                new($"Data/F4SE/Plugins/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1280),
                new($"Data/F4SE/Plugins/{pascalSlug}.ini", false, $"[Fallout4]\nVersion={version}\nTarget={compatibility}\n")
            ],
            "terraria" =>
            [
                new($"{pascalSlug}.tmod", true, SeedTag: $"{modSlug}:{version}:tmod", TargetBytes: 1664),
                new("build.txt", false, $"displayName = {modTitle}\nversion = {version}\n"),
                new($"{pascalSlug}.json", false, $"{{\n  \"mod\": \"{pascalSlug}\",\n  \"version\": \"{version}\"\n}}\n")
            ],
            "world-of-warcraft" =>
            [
                new($"Interface/AddOns/{pascalSlug}/{pascalSlug}.toc", false, $"## Interface: 110007\n## Title: {modTitle}\n## Version: {version}\n{pascalSlug}.lua\n"),
                new($"Interface/AddOns/{pascalSlug}/{pascalSlug}.lua", false, $"-- {modTitle} v{version}\nlocal frame = CreateFrame(\"Frame\")\nframe:RegisterEvent(\"PLAYER_LOGIN\")\n"),
                new($"Interface/AddOns/{pascalSlug}/{pascalSlug}.xml", false, "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\"></Ui>\n")
            ],
            "lethal-company" or "valheim" or "subnautica" =>
            [
                new($"BepInEx/plugins/{pascalSlug}/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1536),
                new($"BepInEx/config/com.modforge.{modSlug}.cfg", false, $"[General]\nVersion = {version}\nEnabled = true\nCompatibility = {compatibility}\n"),
                new("manifest.json", false, $"{{\n  \"name\": \"{pascalSlug}\",\n  \"version_number\": \"{version}\",\n  \"description\": \"{modTitle}\"\n}}\n")
            ],
            "palworld" =>
            [
                new($"Pal/Binaries/Win64/Mods/{pascalSlug}/Scripts/main.lua", false, $"-- {modTitle} v{version}\nprint(\"[{pascalSlug}] Ready for {compatibility}\\n\")\n"),
                new($"Pal/Content/Paks/~mods/{pascalSlug}_P.pak", true, SeedTag: $"{modSlug}:{version}:pak", TargetBytes: 1536),
                new($"Pal/Binaries/Win64/Mods/{pascalSlug}/enabled.ini", false, $"[UE4SS]\nEnabled=1\nVersion={version}\n")
            ],
            "ets2" =>
            [
                new($"{modSlug}-{version}.scs", true, SeedTag: $"{modSlug}:{version}:scs", TargetBytes: 1792),
                new("manifest.sii", false, $"SiiNunit\n{{\nmod_package : .package_name {{\n  package_version: \"{version}\"\n  display_name: \"{modTitle}\"\n  compatible_versions[]: \"{compatibility}.*\"\n}}\n}}\n")
            ],
            "hogwarts-legacy" =>
            [
                new($"Phoenix/Content/Paks/~mods/{pascalSlug}_P.pak", true, SeedTag: $"{modSlug}:{version}:pak", TargetBytes: 1536),
                new($"Phoenix/Content/Paks/~mods/{pascalSlug}_P.ucas", true, SeedTag: $"{modSlug}:{version}:ucas", TargetBytes: 1152),
                new($"Phoenix/Content/Paks/~mods/{pascalSlug}_P.utoc", true, SeedTag: $"{modSlug}:{version}:utoc", TargetBytes: 768)
            ],
            "starfield" =>
            [
                new($"Data/{pascalSlug}.esm", true, SeedTag: $"{modSlug}:{version}:esm", TargetBytes: 1536),
                new($"Data/SFSE/Plugins/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1280),
                new($"Data/Interface/{pascalSlug}.swf", true, SeedTag: $"{modSlug}:{version}:swf", TargetBytes: 1024),
                new($"Data/SFSE/Plugins/{pascalSlug}.ini", false, $"[Starfield]\nVersion={version}\nTarget={compatibility}\n")
            ],
            "monster-hunter-world" =>
            [
                new($"nativePC/plugins/{pascalSlug}.dll", true, SeedTag: $"{modSlug}:{version}:dll", TargetBytes: 1536),
                new($"nativePC/plugins/{pascalSlug}-config.json", false, $"{{\n  \"mod\": \"{pascalSlug}\",\n  \"version\": \"{version}\",\n  \"gamePatch\": \"{compatibility}\"\n}}\n")
            ],
            "kingdom-come-deliverance" =>
            [
                new($"Mods/{pascalSlug}/mod.manifest", false, $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<kcd_mod><info><name>{modTitle}</name><modid>{modSlug}</modid><version>{version}</version></info></kcd_mod>\n"),
                new($"Mods/{pascalSlug}/Data/{pascalSlug}.pak", true, SeedTag: $"{modSlug}:{version}:pak", TargetBytes: 1536),
                new("user.cfg", false, $"-- {modTitle} v{version}\nwh_pl_showfirecursor = 1\n")
            ],
            _ =>
            [
                new($"mods/{pascalSlug}/{pascalSlug}.pak", true, SeedTag: $"{modSlug}:{version}:pak", TargetBytes: 1536),
                new($"mods/{pascalSlug}/{pascalSlug}.ini", false, $"[Mod]\nVersion={version}\nCompatibility={compatibility}\n")
            ]
        };
    }

    private static string ToPascalIdentifier(string slug)
    {
        var parts = slug.Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            sb.Append(char.ToUpperInvariant(part[0]));
            if (part.Length > 1)
            {
                sb.Append(part[1..]);
            }
        }

        return sb.Length > 0 ? sb.ToString() : "ModPackage";
    }

    private static void WriteUtf8Entry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private static void WriteBinaryEntry(ZipArchive zip, string path, string seedTag, int targetBytes)
    {
        // Deterministic structured package payload (avoids MZ/PE header so antivirus stubs stay clean)
        var buffer = new byte[Math.Max(512, targetBytes)];
        Encoding.ASCII.GetBytes("MFMODPKG2").CopyTo(buffer, 0);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedTag));
        for (var offset = 16; offset < buffer.Length; offset += hash.Length)
        {
            var copyLen = Math.Min(hash.Length, buffer.Length - offset);
            Array.Copy(hash, 0, buffer, offset, copyLen);
            hash = SHA256.HashData(hash);
        }

        var entry = zip.CreateEntry(path, CompressionLevel.NoCompression);
        using var stream = entry.Open();
        stream.Write(buffer, 0, buffer.Length);
    }
}
