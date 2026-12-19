using System.CommandLine;
using System.Reflection;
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

    private static readonly Option<bool> NoRestore = new("--no-restore")
    {
        Description = "Do not run dotnet tool restore after creating the tool pin.",
    };

    public static Command Create() =>
        new Command(
                "setup",
                "Switch the project to the mod SDK, pin this tool's version of the SDK and tool where unpinned, " +
                "and detect RimWorld installs to write LocalPaths.props and launch profiles (both git-ignored).")
            .With(Force, GameDirs, NoRestore, CommonOptions.Dotnet)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        UseModSdk(repo);
        PinVersions(repo, result);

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

    private static void UseModSdk(RepoLayout repo)
    {
        var project = Path.GetRelativePath(repo.Root, repo.ProjectFile);
        switch (ProjectSdkUpdater.Update(repo.ProjectFile))
        {
            case ProjectSdkUpdater.Result.Updated:
                Console.WriteLine($"Switched {project} to <Project Sdk=\"{ProjectSdkUpdater.ModSdk}\">.");
                // Only when switching, so a mod that deleted the file does not get it back on every setup.
                if (BuildMetadataWriter.AddIfMissing(repo) is { } buildMetadata)
                {
                    Console.WriteLine($"Added {Path.GetRelativePath(repo.Root, buildMetadata)} (build information for startup logs: BuildMetadata.Summary).");
                }

                break;
            case ProjectSdkUpdater.Result.Unsupported:
                Console.Error.WriteLine(
                    $"warning: {project} does not use Microsoft.NET.Sdk in <Project Sdk=\"...\">; " +
                    $"change it to <Project Sdk=\"{ProjectSdkUpdater.ModSdk}\"> by hand.");
                break;
        }
    }

    private static void PinVersions(RepoLayout repo, ParseResult result)
    {
        var version = ToolVersion();
        var changes = UpdateCommand.PinMissing(repo, version);
        if (changes.Count == 0)
        {
            return;
        }

        Console.WriteLine("Pinned package versions:");
        foreach (var line in changes)
        {
            Console.WriteLine($"  {line}");
        }

        if (!result.GetValue(NoRestore) && changes.Any(line => line.Contains(UpdateCommand.ToolPackageId, StringComparison.Ordinal)))
        {
            UpdateCommand.RestoreTools(repo, CommonOptions.DotnetPath(result));
        }
    }

    /// <summary>The running tool's package version (without +build metadata); the SDK is released with the same version.</summary>
    internal static string ToolVersion()
    {
        var assembly = typeof(SetupCommand).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3)
            ?? throw new ToolException("Could not determine this tool's version.");
        return version.Split('+', 2)[0];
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
