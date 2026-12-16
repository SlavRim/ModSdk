using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class SyncCommand
{
    private static readonly Option<bool> Check = new("--check")
    {
        Description = "Only check that generated files are up to date; exit with 1 if any are stale.",
    };

    public static Command Create() =>
        new Command("sync", "Regenerate the files derived from versions.json and the project: Generated/*.g.props, LoadFolders.xml, About.xml supportedVersions and packageId, solution configurations, and the README version table.")
            .With(Check)
            .WithAction(result => Run(CommonOptions.Repo(result), result.GetValue(Check)));

    public static int Run(RepoLayout repo, bool check)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        // Evaluating the project would need the SDK package, which may not be published yet when
        // this runs in CI, so generated files always use the default Assets/ location.
        var assetsDir = repo.StaticProperties().AssetsDir;
        var writer = new GeneratedFileWriter(check);

        writer.Write(repo.VersionsPropsFile, VersionsPropsGenerator.Generate(table));
        writer.Write(repo.VersionSelectionFile, VersionSelectionGenerator.Generate(table));
        writer.Write(Path.Combine(assetsDir, "LoadFolders.xml"), LoadFoldersGenerator.Generate(table));

        var aboutPath = Path.Combine(assetsDir, "About", "About.xml");
        if (File.Exists(aboutPath))
        {
            writer.Write(aboutPath, AboutUpdater.Update(File.ReadAllText(aboutPath), table, ResolvePackageId(repo)));
        }

        if (repo.SolutionFile is not null)
        {
            writer.Write(
                repo.SolutionFile,
                SolutionGenerator.Update(
                    File.ReadAllText(repo.SolutionFile),
                    table,
                    repo.ProjectFile,
                    repo.SolutionFile));
        }

        if (File.Exists(repo.ReadmeFile))
        {
            var readme = ReadmeTableGenerator.Replace(File.ReadAllText(repo.ReadmeFile), table);
            if (readme is not null)
            {
                writer.Write(repo.ReadmeFile, readme);
            }
        }

        if (check)
        {
            if (writer.Stale.Count > 0)
            {
                Console.WriteLine("Generated version files are out of date:");
                foreach (var path in writer.Stale)
                {
                    Console.WriteLine($"  {path}");
                }

                Console.WriteLine("Run: rim-mod-tool sync");
                return 1;
            }

            Console.WriteLine("Version metadata is up to date.");
            return 0;
        }

        if (writer.Changed.Count == 0)
        {
            Console.WriteLine("Version metadata is already up to date.");
        }
        else
        {
            Console.WriteLine("Updated generated version files:");
            foreach (var path in writer.Changed)
            {
                Console.WriteLine($"  {path}");
            }
        }

        return 0;
    }

    /// <summary>
    /// The project's PackageId: read from the project file when it is a plain value there, otherwise
    /// evaluated through MSBuild (it may come from Directory.Build.props or use properties).
    /// Null when the project sets none, or cannot be evaluated; About.xml's packageId is then left as is.
    /// </summary>
    private static string? ResolvePackageId(RepoLayout repo)
    {
        var packageId = ModProperties.ReadProperty(repo.ProjectFile, "PackageId")
            ?? repo.Properties(DotnetLocator.Resolve(null)).PackageId;

        if (packageId is not null && !AboutUpdater.IsValidPackageId(packageId))
        {
            Console.Error.WriteLine(
                $"warning: PackageId '{packageId}' is not a valid RimWorld packageId (letters and digits in at least two parts separated by periods, such as Author.ModName, at most 60 characters).");
        }

        return packageId;
    }
}
