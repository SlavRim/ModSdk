using System.CommandLine;
using System.Text.Json;
using System.Xml.Linq;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;
using SlavRim.ModTool.Verification;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Commands;

public static class VerifyCommand
{
    private static readonly Option<string[]> Versions =
        CommonOptions.Versions("Game versions to verify (repeatable or comma-separated). Defaults to every version in versions.json.");

    private static readonly Option<BuildConfiguration> Configuration = CommonOptions.Configuration(BuildConfiguration.Release);

    private static readonly Option<bool> NoBuild = new("--no-build")
    {
        Description = "Check the existing build/<ModName>/ output without building first.",
    };

    public static Command Create() =>
        new Command(
                "verify",
                "Build game versions as build does (deploying them to the game unless --no-deploy is given) and check the packaged output: " +
                "About.xml, LoadFolders.xml, assemblies, build-info.json, and language XML; warns when translations' Keyed keys differ from English.")
            .With(Versions, Configuration, NoBuild, CommonOptions.NoDeploy, CommonOptions.AllowExperimental, CommonOptions.Refs, CommonOptions.Dotnet)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var options = new ModVerifier.Options(
            new BuildSettings(result.GetValue(Configuration), Deploy: !result.GetValue(CommonOptions.NoDeploy), result.GetValue(CommonOptions.Refs)),
            Build: !result.GetValue(NoBuild),
            AllowExperimental: result.GetValue(CommonOptions.AllowExperimental));

        var versions = CommonOptions.ResolveVersions(table, result.GetValue(Versions));
        return ModVerifier.Verify(repo, CommonOptions.DotnetPath(result), versions, options) ? 0 : 1;
    }
}

public static class ModVerifier
{
    /// <param name="Settings">How to build, as <c>build</c> would (including whether to deploy); its configuration is also the one the output is checked against.</param>
    public sealed record Options(BuildSettings Settings, bool Build, bool AllowExperimental);

    /// <summary>Optionally builds, then checks the packaged output. Returns false if a required check failed.</summary>
    public static bool Verify(RepoLayout repo, string dotnet, IReadOnlyList<VersionDefinition> versions, Options options)
    {
        var failures = new List<Failure>();

        if (options.Build)
        {
            foreach (var version in versions)
            {
                try
                {
                    BuildService.Build(repo, version, dotnet, options.Settings);
                }
                catch (ToolException exception)
                {
                    failures.Add(new Failure(version.Version, exception.Message));
                }
            }
        }

        var properties = repo.Properties(dotnet);
        var modRoot = properties.ModOutputDir;

        Console.WriteLine();
        Console.WriteLine($"Checking packaged output in {modRoot}...");

        CheckAbout(modRoot, versions, failures);
        CheckLoadFolders(modRoot, versions, failures);

        foreach (var version in versions)
        {
            CheckVersion(properties, version, options.Settings.Configuration, failures);
        }

        CheckLanguages(modRoot, failures);
        var warnings = CheckTranslationKeys(modRoot, versions);

        Console.WriteLine();
        if (warnings > 0)
        {
            Console.WriteLine($"{warnings} warning(s); they do not fail verification.");
        }

        var experimental = versions.Where(version => version.Experimental).Select(version => version.Version).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fatal = options.AllowExperimental
            ? failures.Where(failure => failure.Version is null || !experimental.Contains(failure.Version)).ToList()
            : failures;

        if (fatal.Count > 0)
        {
            Console.WriteLine($"{fatal.Count} check(s) failed.");
            return false;
        }

        if (fatal.Count < failures.Count)
        {
            Console.WriteLine("Experimental failures were ignored.");
            Console.WriteLine(
                $"All required checks passed for: {string.Join(", ", versions.Where(version => !version.Experimental).Select(version => version.Version))}");
            return true;
        }

        Console.WriteLine($"All checks passed for: {string.Join(", ", versions.Select(version => version.Version))}");
        return true;
    }

    /// <summary>A failed check; <see cref="Version"/> is set when the failure concerns one game version only.</summary>
    private sealed record Failure(string? Version, string Message);

    private static void Fail(List<Failure> failures, string? version, string message)
    {
        failures.Add(new Failure(version, message));
        Report(false, message);
    }

    private static void CheckAbout(string modRoot, IReadOnlyList<VersionDefinition> versions, List<Failure> failures)
    {
        var aboutPath = Path.Combine(modRoot, "About", "About.xml");
        if (!File.Exists(aboutPath))
        {
            Fail(failures, null, "missing About/About.xml");
        }
        else
        {
            Report(true, "About/About.xml exists");
            var supported = XDocument.Load(aboutPath)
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
                    Fail(failures, version.Version, $"About.xml does not list {version.Version}");
                }
            }
        }

        // Optional: RimWorld and the Workshop fall back to a default image.
        var previews = SteamWorkshop.PreviewFileNames.Where(name => File.Exists(Path.Combine(modRoot, "About", name))).ToList();
        if (previews.Count > 0)
        {
            Report(true, string.Join(", ", previews.Select(name => $"About/{name}")) + (previews.Count > 1 ? " exist" : " exists"));
        }
        else
        {
            Info("no About/Preview.png or About/Preview.gif (optional)");
        }
    }

    private static void CheckLoadFolders(string modRoot, IReadOnlyList<VersionDefinition> versions, List<Failure> failures)
    {
        var loadFoldersPath = Path.Combine(modRoot, "LoadFolders.xml");
        if (!File.Exists(loadFoldersPath))
        {
            Fail(failures, null, "missing LoadFolders.xml");
            return;
        }

        Report(true, "LoadFolders.xml exists");
        var loadFolders = XDocument.Load(loadFoldersPath);
        foreach (var version in versions)
        {
            var node = loadFolders.Descendants($"v{version.Version}").FirstOrDefault();
            if (node is null)
            {
                Fail(failures, version.Version, $"LoadFolders.xml has no v{version.Version} entry");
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
                    Fail(failures, version.Version, $"LoadFolders v{version.Version} references missing folder '{name}'");
                }
            }
        }
    }

    private static void CheckVersion(ModProperties properties, VersionDefinition version, BuildConfiguration configurationKind, List<Failure> failures)
    {
        var assemblies = properties.VersionAssemblyDir(version.Version);
        foreach (var name in new[] { ".dll", ".pdb", ".xml" }.Select(extension => properties.AssemblyName + extension))
        {
            var path = Path.Combine(assemblies, name);
            if (File.Exists(path))
            {
                Report(true, $"{version.Version}: {name}");
            }
            else
            {
                Fail(failures, version.Version, $"{version.Version}: missing {path}");
            }
        }

        if (File.Exists(Path.Combine(assemblies, $"{properties.AssemblyName}.deps.json")))
        {
            Fail(failures, version.Version, $"{version.Version}: {properties.AssemblyName}.deps.json should not be shipped in Assemblies");
        }

        var infoPath = Path.Combine(properties.VersionOutputDir(version.Version), "build-info.json");
        if (!File.Exists(infoPath))
        {
            Fail(failures, version.Version, $"{version.Version}: missing build-info.json");
            return;
        }

        try
        {
            using var info = JsonDocument.Parse(File.ReadAllText(infoPath));
            var root = info.RootElement;
            var gameVersion = root.GetProperty("gameVersion").GetString();
            var targetFramework = root.GetProperty("targetFramework").GetString();
            var configuration = root.GetProperty("configuration").GetString() ?? string.Empty;
            var commit = root.TryGetProperty("commit", out var commitElement) ? commitElement.GetString() : null;
            var modVersion = root.TryGetProperty("version", out var versionElement) ? versionElement.GetString() : null;
            var expectedConfiguration = BuildService.Configuration(version, configurationKind);
            var before = failures.Count;

            if (!string.Equals(gameVersion, version.Version, StringComparison.Ordinal))
            {
                Fail(failures, version.Version, $"{version.Version}: build-info.json says gameVersion={gameVersion}");
            }

            if (!string.Equals(targetFramework, version.TargetFramework, StringComparison.Ordinal))
            {
                Fail(failures, version.Version, $"{version.Version}: expected {version.TargetFramework}, build-info.json says {targetFramework}");
            }

            if (!string.Equals(configuration, expectedConfiguration, StringComparison.Ordinal))
            {
                var hint = $"build with -c {configurationKind}, or verify with -c {(configurationKind == BuildConfiguration.Release ? BuildConfiguration.Debug : BuildConfiguration.Release)}";
                Fail(failures, version.Version, $"{version.Version}: built as {configuration}, expected {expectedConfiguration} ({hint})");
            }

            if (failures.Count == before)
            {
                Report(true, $"{version.Version}: build-info.json ({modVersion ?? "no version"}, {configuration}, {targetFramework}, {commit})");
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Fail(failures, version.Version, $"{version.Version}: build-info.json is invalid: {exception.Message}");
        }
    }

    private static void CheckLanguages(string modRoot, List<Failure> failures)
    {
        var languages = Path.Combine(modRoot, "Languages");
        if (!Directory.Exists(languages))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(languages, "*.xml", SearchOption.AllDirectories))
        {
            try
            {
                XDocument.Load(file);
                Report(true, $"language XML: {Path.GetRelativePath(languages, file)}");
            }
            catch (Exception exception) when (exception is System.Xml.XmlException or IOException)
            {
                Fail(failures, null, $"language XML is invalid: {file}: {exception.Message}");
            }
        }
    }

    /// <summary>
    /// Warns (without failing) when a language's Keyed keys differ from English. Each game version is
    /// checked against the Languages folders it loads per LoadFolders.xml (the mod root alone when there
    /// is no LoadFolders.xml); a warning shared by every version is printed once without a version.
    /// Returns the number of warnings.
    /// </summary>
    private static int CheckTranslationKeys(string modRoot, IReadOnlyList<VersionDefinition> versions)
    {
        XDocument? loadFolders = null;
        try
        {
            var path = Path.Combine(modRoot, "LoadFolders.xml");
            loadFolders = File.Exists(path) ? XDocument.Load(path) : null;
        }
        catch (Exception exception) when (exception is System.Xml.XmlException or IOException)
        {
            // Reported by CheckLoadFolders; fall back to the mod root.
        }

        var found = new List<(string Message, List<string> Versions)>();
        foreach (var version in versions)
        {
            var folders = loadFolders?.Descendants($"v{version.Version}").FirstOrDefault()?.Elements("li").Select(entry => entry.Value.Trim()).ToList();
            var roots = (folders is { Count: > 0 } ? folders : ["/"])
                .Select(name => Path.Combine(name == "/" ? modRoot : Path.Combine(modRoot, name), "Languages"));

            foreach (var message in TranslationChecker.Check(roots))
            {
                var index = found.FindIndex(entry => entry.Message == message);
                if (index < 0)
                {
                    found.Add((message, [version.Version]));
                }
                else
                {
                    found[index].Versions.Add(version.Version);
                }
            }
        }

        foreach (var (message, affected) in found)
        {
            Warn(affected.Count == versions.Count ? $"translations: {message}" : $"translations ({string.Join(", ", affected)}): {message}");
        }

        return found.Count;
    }

    private static void Warn(string message)
    {
        var original = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Write("WARN ");
        Console.ForegroundColor = original;
        Console.WriteLine(message);
    }

    private static void Info(string message)
    {
        var original = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write("INFO ");
        Console.ForegroundColor = original;
        Console.WriteLine(message);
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
