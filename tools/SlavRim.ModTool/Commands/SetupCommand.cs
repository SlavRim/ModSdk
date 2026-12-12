using System.Text.Json;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class SetupCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var installs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (version, directory) in SteamLocator.FindRimWorldInstalls())
        {
            installs[version] = directory;
        }

        foreach (var directory in cli.GetList("rimworld-dir"))
        {
            if (!Directory.Exists(directory))
            {
                Console.Error.WriteLine($"warning: RimWorld directory does not exist: {directory}");
                continue;
            }

            var version = SteamLocator.DetectVersion(directory)
                ?? throw new InvalidOperationException($"{directory} has no readable Version.txt.");
            installs[version] = Path.GetFullPath(directory);
        }

        var ordered = table.Versions
            .Where(version => installs.ContainsKey(version.Version))
            .Select(version => (version.Version, installs[version.Version]))
            .ToList();

        if (File.Exists(repo.LocalPathsFile) && !cli.Has("force"))
        {
            Console.WriteLine("LocalPaths.props already exists; not overwriting it.");
            PrintDetected(ordered);
            Console.WriteLine("Re-run with --force to replace LocalPaths.props.");
            return 0;
        }

        if (ordered.Count == 0)
        {
            Console.WriteLine("No RimWorld installations detected; builds will use NuGet reference assemblies.");
            return 0;
        }

        LocalPaths.Write(repo.LocalPathsFile, ordered);
        Console.WriteLine($"Wrote {repo.LocalPathsFile}");

        if (OperatingSystem.IsWindows())
        {
            WriteLaunchSettings(repo, table, installs);
        }

        PrintDetected(ordered);

        var defaultVersion = table.DefaultVersion;
        var exampleVersion = table.Versions.FirstOrDefault(version => version.Version != defaultVersion)?.Version
            ?? defaultVersion;

        Console.WriteLine();
        Console.WriteLine("Next steps:");
        Console.WriteLine($"  dotnet build                              # defaults to {defaultVersion}_DEBUG");
        Console.WriteLine($"  dotnet build -c {exampleVersion}_DEBUG    # a specific version");
        Console.WriteLine($"  rim-mod-tool dev --version {defaultVersion}");
        Console.WriteLine("  rim-mod-tool verify");
        return 0;
    }

    private static void WriteLaunchSettings(
        RepoLayout repo,
        VersionTable table,
        IReadOnlyDictionary<string, string> installs)
    {
        var profiles = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var version in table.Versions)
        {
            if (!installs.TryGetValue(version.Version, out var directory))
            {
                continue;
            }

            var executable = GamePaths.ResolveExecutable(version, directory);
            if (executable is null)
            {
                continue;
            }

            profiles[$"RimWorld {version.Version}"] = new
            {
                commandName = "Executable",
                executablePath = executable,
                commandLineArgs = "-quicktest",
            };
        }

        if (profiles.Count == 0)
        {
            return;
        }

        var path = Path.Combine(repo.Root, "src", "Properties", "launchSettings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(new { profiles }, JsonOptions) + Environment.NewLine);
        Console.WriteLine($"Wrote {path}");
    }

    private static void PrintDetected(IReadOnlyList<(string Version, string Directory)> installs)
    {
        Console.WriteLine();
        Console.WriteLine("RimWorld installations:");
        if (installs.Count == 0)
        {
            Console.WriteLine("  (none)");
        }

        foreach (var (version, directory) in installs)
        {
            Console.WriteLine($"  {version} -> {directory}");
        }
    }
}
