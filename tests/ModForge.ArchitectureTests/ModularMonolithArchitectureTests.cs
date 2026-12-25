using System.Xml.Linq;
using ModForge.Modules.Games.Domain;
using ModForge.Modules.Identity.Domain;
using ModForge.Modules.Mods.Domain;
using ModForge.Platform.Options;
using ModForge.SharedKernel.Results;
using NetArchTest.Rules;
using Xunit;

namespace ModForge.ArchitectureTests;

public sealed class ModularMonolithArchitectureTests
{
    private static readonly Dictionary<string, string[]> AllowedModuleReferences = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ModForge.Modules.Identity"] = ["ModForge.SharedKernel", "ModForge.Platform"],
        ["ModForge.Modules.Games"] = ["ModForge.SharedKernel", "ModForge.Platform"],
        ["ModForge.Modules.Mods"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Games", "ModForge.Modules.Identity"],
        ["ModForge.Modules.Files"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Mods"],
        ["ModForge.Modules.Search"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Games", "ModForge.Modules.Mods"],
        ["ModForge.Modules.ModManagerApi"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Games", "ModForge.Modules.Mods", "ModForge.Modules.Files"],
        ["ModForge.Modules.Moderation"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Mods"],
        ["ModForge.Modules.CreatorStudio"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Mods", "ModForge.Modules.Files"],
        ["ModForge.Modules.Notifications"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Mods"],
        ["ModForge.Modules.Community"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Mods", "ModForge.Modules.Files"],
        ["ModForge.Modules.Collections"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Games", "ModForge.Modules.Mods", "ModForge.Modules.Identity"],
        ["ModForge.Modules.Forum"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Notifications"],
        ["ModForge.Modules.Monetization"] = ["ModForge.SharedKernel", "ModForge.Platform", "ModForge.Modules.Identity", "ModForge.Modules.Mods"]
    };

    [Fact]
    public void SharedKernel_Should_Not_Depend_On_Platform_Or_Modules()
    {
        var result = Types.InAssembly(typeof(Result).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("ModForge.Platform", "ModForge.Modules", "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Platform_Should_Not_Depend_On_Any_Module()
    {
        var result = Types.InAssembly(typeof(DatabaseOptions).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("ModForge.Modules", "ModForge.Host")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Identity_Should_Not_Depend_On_Other_Modules()
    {
        var result = Types.InAssembly(typeof(ApplicationUser).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ModForge.Modules.Games",
                "ModForge.Modules.Mods",
                "ModForge.Modules.Files",
                "ModForge.Modules.Search",
                "ModForge.Modules.Monetization",
                "ModForge.Modules.Notifications",
                "ModForge.Modules.Forum",
                "ModForge.Modules.Community",
                "ModForge.Modules.Moderation")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Mods_Domain_Should_Not_Depend_On_EfCore_Or_AspNetCore()
    {
        var result = Types.InAssembly(typeof(Mod).Assembly)
            .That()
            .ResideInNamespace("ModForge.Modules.Mods.Domain")
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Games_Domain_Should_Not_Depend_On_EfCore_Or_AspNetCore()
    {
        var result = Types.InAssembly(typeof(Game).Assembly)
            .That()
            .ResideInNamespace("ModForge.Modules.Games.Domain")
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void All_13_Modules_Should_Follow_Strict_6_Layer_DAG()
    {
        var repoRoot = FindRepoRoot();
        var modulesDir = Path.Combine(repoRoot, "src", "Modules");
        var csprojFiles = Directory.GetFiles(modulesDir, "ModForge.Modules.*.csproj", SearchOption.AllDirectories);

        Assert.Equal(13, csprojFiles.Length);

        var graph = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var csproj in csprojFiles)
        {
            var moduleName = Path.GetFileNameWithoutExtension(csproj);
            Assert.True(AllowedModuleReferences.TryGetValue(moduleName, out var allowed), $"Unexpected module: {moduleName}");

            var doc = XDocument.Load(csproj);
            var refs = doc.Descendants("ProjectReference")
                .Select(el => el.Attribute("Include")?.Value ?? string.Empty)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(Path.GetFileNameWithoutExtension)
                .OfType<string>()
                .ToList();

            foreach (var target in refs)
            {
                Assert.Contains(target, allowed);
            }

            graph[moduleName] = refs.Where(r => r.StartsWith("ModForge.Modules.", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Verify zero cycles across the 13 modules
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool HasCycle(string node)
        {
            if (stack.Contains(node)) return true;
            if (!visited.Add(node)) return false;

            stack.Add(node);
            if (graph.TryGetValue(node, out var neighbors))
            {
                foreach (var next in neighbors)
                {
                    if (HasCycle(next)) return true;
                }
            }

            stack.Remove(node);
            return false;
        }

        foreach (var module in graph.Keys)
        {
            Assert.False(HasCycle(module), $"Cycle detected involving module {module}.");
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ModForge.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate ModForge.slnx repository root.");
    }
}
