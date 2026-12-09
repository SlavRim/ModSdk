using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class AddVersionCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var version = cli.Get("version")
            ?? throw new InvalidOperationException("--version is required, for example --version 1.8.");
        var refPackage = cli.Get("ref-package")
            ?? throw new InvalidOperationException("--ref-package is required, for example --ref-package 1.8.5033.");

        if (!VersionDefinition.IsValidVersion(version))
        {
            throw new InvalidOperationException($"Version must look like 1.8, not '{version}'.");
        }

        if (table.Versions.Any(existing => string.Equals(existing.Version, version, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"versions.json already contains {version}.");
        }

        var latest = table.Versions[^1];
        var definition = new VersionDefinition
        {
            Version = version,
            TargetFramework = cli.Get("target-framework") ?? latest.TargetFramework,
            RefPackage = refPackage,
            Executable = cli.Get("executable") ?? latest.Executable,
            ManagedSubdir = cli.Get("managed-subdir") ?? string.Empty,
            LocalRefsSupported = cli.Has("local-refs"),
            Experimental = cli.Has("experimental"),
        };

        table.Versions.Add(definition);
        if (cli.Has("make-default"))
        {
            table.DefaultVersion = version;
        }

        table.Validate();
        VersionTableStore.Save(repo.VersionsFile, table);

        var syncResult = SyncVersionsCommand.Run(repo, CommandLine.Parse(Array.Empty<string>()));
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
