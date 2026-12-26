using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class AddVersionCommand
{
    private static readonly Option<string> Version = new("--version")
    {
        Description = "The game version to add, for example 1.8.",
        HelpName = "VERSION",
        Required = true,
    };

    private static readonly Option<string> RefPackage = new("--ref-package")
    {
        Description = "The Krafs.Rimworld.Ref package version for this game version, for example 1.8.5033.",
        HelpName = "VERSION",
        Required = true,
    };

    private static readonly Option<string?> TargetFramework = new("--target-framework")
    {
        Description = "Target framework. Defaults to the newest existing version's.",
        HelpName = "TFM",
    };

    private static readonly Option<string?> Harmony = new("--harmony")
    {
        Description = "Lib.Harmony version for this game version, for example 3.*-*. Defaults to the newest existing version's.",
        HelpName = "VERSION",
    };

    private static readonly Option<string?> Executable = new("--executable")
    {
        Description = "Windows game executable. Defaults to the newest existing version's.",
        HelpName = "FILE",
    };

    private static readonly Option<string?> ManagedSubdir = new("--managed-subdir")
    {
        Description = "Folder with the game's managed assemblies, relative to the install. Defaults to the newest existing version's.",
        HelpName = "PATH",
    };

    private static readonly Option<bool> LocalRefs = new("--local-refs-supported")
    {
        Description = "Allow compiling this version against a local game install.",
    };

    private static readonly Option<bool> Experimental = new("--experimental")
    {
        Description = "Mark the version experimental: verify --allow-experimental tolerates its failures.",
    };

    private static readonly Option<bool> MakeDefault = new("--make-default")
    {
        Description = "Make it the default version.",
    };

    public static Command Create() =>
        new Command("add-version", "Add a game version to versions.json and regenerate the derived files.")
            .With(Version, RefPackage, Harmony, TargetFramework, Executable, ManagedSubdir, LocalRefs, Experimental, MakeDefault)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var version = result.GetValue(Version)!;
        if (!VersionDefinition.IsValidVersion(version))
        {
            throw new ToolException($"Version must look like 1.8, not '{version}'.");
        }

        if (table.Find(version) is not null)
        {
            throw new ToolException($"versions.json already contains {version}.");
        }

        var latest = table.Versions.MaxBy(existing => VersionDefinition.Parse(existing.Version))!;
        table.Versions.Add(new VersionDefinition
        {
            Version = version,
            TargetFramework = result.GetValue(TargetFramework) ?? latest.TargetFramework,
            RefPackage = result.GetValue(RefPackage)!,
            Harmony = result.GetValue(Harmony) ?? latest.Harmony,
            Executable = result.GetValue(Executable) ?? latest.Executable,
            ManagedSubdir = result.GetValue(ManagedSubdir) ?? latest.ManagedSubdir,
            LocalRefsSupported = result.GetValue(LocalRefs),
            Experimental = result.GetValue(Experimental),
        });

        table.Versions.Sort((left, right) => VersionDefinition.Parse(left.Version).CompareTo(VersionDefinition.Parse(right.Version)));
        if (result.GetValue(MakeDefault))
        {
            table.DefaultVersion = version;
        }

        table.Validate();
        VersionTableStore.Save(repo.VersionsFile, table);

        var syncResult = SyncCommand.Run(repo, check: false);
        if (syncResult != 0)
        {
            return syncResult;
        }

        Console.WriteLine();
        Console.WriteLine($"Added game version {version} to versions.json.");
        Console.WriteLine("Next steps:");
        Console.WriteLine($"  - Add Assets/{version}/ only if that version needs its own XML.");
        Console.WriteLine($"  - Run: rim-mod-tool verify --version {version}");
        return 0;
    }
}
