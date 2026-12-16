using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class SetupCommand
{
    private static readonly Option<bool> Force = new("--force")
    {
        Description = "Replace an existing LocalPaths.props.",
    };

    private static readonly Option<string[]> GameDirs = new("--game-dir")
    {
        Description = "A RimWorld install to use in addition to the detected Steam installs. Repeatable; the version is read from its Version.txt.",
        HelpName = "PATH",
        AllowMultipleArgumentsPerToken = true,
    };

    public static Command Create() =>
        new Command("setup", "Detect RimWorld installs and write LocalPaths.props and launch profiles (both git-ignored). In a mod copied from ExampleMod, also delete its sdk-update workflow.")
            .With(Force, GameDirs)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        if (TemplateCleanup.RemoveExampleOnlyFiles(repo) is { } removed)
        {
            Console.WriteLine($"Removed {Path.GetRelativePath(repo.Root, removed)}: it only keeps {TemplateCleanup.ExampleRepository} on the latest SDK. Commit the deletion; run rim-mod-tool update to move to a new SDK.");
        }

        var installs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (version, directory) in SteamLocator.FindRimWorldInstalls())
        {
            installs[version] = directory;
        }

        foreach (var directory in result.GetValue(GameDirs) ?? [])
        {
            if (!Directory.Exists(directory))
            {
                Console.Error.WriteLine($"warning: RimWorld directory does not exist: {directory}");
                continue;
            }

            var version = SteamLocator.DetectVersion(directory)
                ?? throw new ToolException($"{directory} has no readable Version.txt.");
            installs[version] = Path.GetFullPath(directory);
        }

        var ordered = table.Versions
            .Where(version => installs.ContainsKey(version.Version))
            .Select(version => (version.Version, installs[version.Version]))
            .ToList();

        if (File.Exists(repo.LocalPathsFile) && !result.GetValue(Force))
        {
            Console.WriteLine("LocalPaths.props already exists; not overwriting it.");
            PrintDetected(ordered);
            WriteLaunchSettings(repo, table);
            Console.WriteLine("Re-run with --force to replace LocalPaths.props.");
            return 0;
        }

        if (ordered.Count == 0)
        {
            Console.WriteLine("No RimWorld installations detected; builds will use NuGet reference assemblies and skip deploying.");
            return 0;
        }

        LocalPaths.Write(repo.LocalPathsFile, ordered);
        Console.WriteLine($"Wrote {repo.LocalPathsFile}");

        WriteLaunchSettings(repo, table);

        PrintDetected(ordered);

        var defaultVersion = table.DefaultVersion;
        var exampleVersion = table.Versions.FirstOrDefault(version => version.Version != defaultVersion)?.Version
            ?? defaultVersion;

        Console.WriteLine();
        Console.WriteLine("Next steps:");
        string[][] steps =
        [
            ["dotnet build", $"build and deploy {defaultVersion}_DEBUG"],
            [$"dotnet build -c {exampleVersion}_DEBUG", "a specific version"],
            [$"rim-mod-tool dev --version {defaultVersion}", "build, deploy, launch, and tail Player.log"],
            ["rim-mod-tool verify", "build every version in Release and check the output"],
        ];
        var width = steps.Max(step => step[0].Length) + 2;
        foreach (var step in steps)
        {
            Console.WriteLine($"  {step[0].PadRight(width)}# {step[1]}");
        }
        return 0;
    }

    private static void WriteLaunchSettings(RepoLayout repo, VersionTable table)
    {
        if (LaunchSettingsWriter.WriteFromLocalPaths(repo, table))
        {
            Console.WriteLine($"Wrote {repo.LaunchSettingsFile}");
        }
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
