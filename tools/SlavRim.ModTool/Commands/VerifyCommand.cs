using System.Text.Json;
using System.Xml.Linq;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class VerifyCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var versions = CommandLineHelpers.ResolveVersions(cli, table);
        var dotnet = DotnetLocator.Resolve(cli.Get("dotnet"));
        var release = cli.Has("release");
        var noBuild = cli.Has("no-build");
        var localRefs = cli.Has("local-refs");
        var allowExperimental = cli.Has("allow-experimental");

        var errors = new List<string>();

        if (!noBuild)
        {
            foreach (var version in versions)
            {
                try
                {
                    BuildService.Build(repo, version, dotnet, release, false, localRefs);
                }
                catch (Exception exception)
                {
                    errors.Add($"{version.Version}: {exception.Message}");
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("Checking packaged output...");

        var modRoot = repo.ModOutputDir;
        var aboutPath = Path.Combine(modRoot, "About", "About.xml");
        var loadFoldersPath = Path.Combine(modRoot, "LoadFolders.xml");

        if (File.Exists(aboutPath))
        {
            Report(true, "About/About.xml exists");
            var about = XDocument.Load(aboutPath);
            var supported = about
                .Descendants("supportedVersions")
                .Elements("li")
                .Select(element => element.Value.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var version in versions)
            {
                if (supported.Contains(version.Version))
                {
                    Report(true, $"About.xml lists {version.Version}");
                }
                else
                {
                    errors.Add($"About.xml does not list {version.Version}");
                    Report(false, $"About.xml does not list {version.Version}");
                }
            }
        }
        else
        {
            errors.Add("missing About/About.xml");
            Report(false, "missing About/About.xml");
        }

        var previewPath = Path.Combine(modRoot, "About", "Preview.png");
        if (File.Exists(previewPath))
        {
            Report(true, "About/Preview.png exists");
        }
        else
        {
            errors.Add("missing About/Preview.png");
            Report(false, "missing About/Preview.png");
        }

        if (File.Exists(loadFoldersPath))
        {
            Report(true, "LoadFolders.xml exists");
            var loadFolders = XDocument.Load(loadFoldersPath);
            foreach (var version in versions)
            {
                var node = loadFolders
                    .Descendants($"v{version.Version}")
                    .FirstOrDefault();

                if (node is null)
                {
                    errors.Add($"LoadFolders.xml has no v{version.Version} entry");
                    Report(false, $"LoadFolders.xml has no v{version.Version} entry");
                    continue;
                }

                foreach (var entry in node.Elements("li"))
                {
                    var name = entry.Value.Trim();
                    var path = name == "/" ? modRoot : Path.Combine(modRoot, name);
                    if (Directory.Exists(path))
                    {
                        Report(true, $"LoadFolders v{version.Version} -> {name}");
                    }
                    else
                    {
                        errors.Add($"LoadFolders v{version.Version} references missing folder '{name}'");
                        Report(false, $"LoadFolders v{version.Version} references missing folder '{name}'");
                    }
                }
            }
        }
        else
        {
            errors.Add("missing LoadFolders.xml");
            Report(false, "missing LoadFolders.xml");
        }

        foreach (var version in versions)
        {
            errors.AddRange(VerifyVersion(repo, version, modRoot));
        }

        var languages = Path.Combine(modRoot, "Languages");
        if (Directory.Exists(languages))
        {
            foreach (var file in Directory.EnumerateFiles(languages, "*.xml", SearchOption.AllDirectories))
            {
                try
                {
                    XDocument.Load(file);
                    Report(true, $"language XML: {Path.GetFileName(file)}");
                }
                catch (Exception exception)
                {
                    errors.Add($"language XML is invalid: {file}: {exception.Message}");
                    Report(false, $"language XML is invalid: {file}");
                }
            }
        }

        Console.WriteLine();
        var fatalErrors = allowExperimental
            ? errors.Where(error => !IsExperimentalError(error, versions)).ToList()
            : errors;

        if (fatalErrors.Count > 0)
        {
            Console.WriteLine($"{fatalErrors.Count} check(s) failed.");
            return 1;
        }

        if (allowExperimental && fatalErrors.Count < errors.Count)
        {
            Console.WriteLine("Experimental failures were ignored.");
            Console.WriteLine(
                $"All required checks passed for: {string.Join(", ", versions.Where(version => !version.Experimental).Select(version => version.Version))}");
            return 0;
        }

        Console.WriteLine($"All checks passed for: {string.Join(", ", versions.Select(version => version.Version))}");
        return 0;
    }

    private static bool IsExperimentalError(string error, IReadOnlyList<VersionDefinition> versions)
    {
        foreach (var version in versions.Where(version => version.Experimental))
        {
            if (error.StartsWith($"{version.Version}:", StringComparison.Ordinal)
                || error.StartsWith($"LoadFolders v{version.Version} ", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> VerifyVersion(RepoLayout repo, VersionDefinition version, string modRoot)
    {
        var errors = new List<string>();
        var versionRoot = repo.VersionOutputDir(version.Version);
        var assemblies = Path.Combine(versionRoot, "Assemblies");
        var names = new[]
        {
            $"{repo.AssemblyName}.dll",
            $"{repo.AssemblyName}.pdb",
            $"{repo.AssemblyName}.xml",
        };

        foreach (var name in names)
        {
            var path = Path.Combine(assemblies, name);
            if (File.Exists(path))
            {
                Report(true, $"{version.Version}: {name}");
            }
            else
            {
                errors.Add($"{version.Version}: missing {path}");
                Report(false, $"{version.Version}: missing {path}");
            }
        }

        var deps = Path.Combine(assemblies, $"{repo.AssemblyName}.deps.json");
        if (File.Exists(deps))
        {
            errors.Add($"{version.Version}: {repo.AssemblyName}.deps.json should not be shipped in Assemblies");
            Report(false, $"{version.Version}: {repo.AssemblyName}.deps.json should not be shipped");
        }

        var infoPath = Path.Combine(versionRoot, "build-info.json");
        if (!File.Exists(infoPath))
        {
            errors.Add($"{version.Version}: missing build-info.json");
            Report(false, $"{version.Version}: missing build-info.json");
            return errors;
        }

        try
        {
            using var info = JsonDocument.Parse(File.ReadAllText(infoPath));
            var root = info.RootElement;
            var gameVersion = root.GetProperty("gameVersion").GetString();
            var targetFramework = root.GetProperty("targetFramework").GetString();
            var configuration = root.GetProperty("configuration").GetString() ?? string.Empty;
            var commit = root.TryGetProperty("commit", out var commitElement) ? commitElement.GetString() : null;

            if (!string.Equals(gameVersion, version.Version, StringComparison.Ordinal))
            {
                errors.Add($"{version.Version}: build-info.json says gameVersion={gameVersion}");
                Report(false, $"{version.Version}: build-info.json says gameVersion={gameVersion}");
            }

            if (!string.Equals(targetFramework, version.TargetFramework, StringComparison.Ordinal))
            {
                errors.Add($"{version.Version}: expected {version.TargetFramework}, build-info.json says {targetFramework}");
                Report(false, $"{version.Version}: expected {version.TargetFramework}, build-info.json says {targetFramework}");
            }

            var configurationMatches =
                configuration.StartsWith(version.Version, StringComparison.Ordinal);

            if (!configurationMatches)
            {
                errors.Add($"{version.Version}: build-info.json configuration={configuration}");
                Report(false, $"{version.Version}: build-info.json configuration={configuration}");
            }

            if (!errors.Any(error => error.Contains("build-info.json", StringComparison.Ordinal)))
            {
                Report(true, $"{version.Version}: build-info.json ({configuration}, {targetFramework}, {commit})");
            }
        }
        catch (Exception exception)
        {
            errors.Add($"{version.Version}: build-info.json is invalid: {exception.Message}");
            Report(false, $"{version.Version}: build-info.json is invalid");
        }

        return errors;
    }

    private static void Report(bool success, string message)
    {
        var original = Console.ForegroundColor;
        Console.ForegroundColor = success ? ConsoleColor.Green : ConsoleColor.Red;
        Console.Write(success ? "OK   " : "FAIL ");
        Console.ForegroundColor = original;
        Console.WriteLine(message);
    }
}
