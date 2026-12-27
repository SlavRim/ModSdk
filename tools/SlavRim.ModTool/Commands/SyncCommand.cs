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

    private static readonly Option<bool> Force = new("--force")
    {
        Description = "Regenerate LoadFolders.xml from versions.json only, discarding entries added to it by hand (also replaces a file that is not valid XML).",
    };

    public static Command Create() =>
        new Command("sync", "Regenerate the files derived from versions.json, the project and the README: Generated/*.g.props, LoadFolders.xml, About.xml supportedVersions, packageId, url (from the git upstream remote, or origin) and description, solution configurations, and the README version table. " +
                            $"The {ExampleModSync.WorkflowsDir} {string.Join(" and ", ExampleModSync.Workflows)}, the {ExampleModSync.Agents} and the {ExampleModSync.EditorConfig} a mod has are also replaced with ExampleMod's latest ({ExampleModSync.Agents} with the mod's names), except one with an ignore file in the mod's root ({string.Join(", ", ExampleModSync.Files.Select(ExampleModSync.IgnoreFileName))}); not with --check.")
            .With(Check)
            .With(Force)
            .WithAction(result =>
            {
                var check = result.GetValue(Check);
                var download = check ? null : (Func<string, string>)ExampleModSync.Download;
                return Run(CommonOptions.Repo(result), check, result.GetValue(Force), download);
            });

    /// <param name="downloadExampleModFile">
    /// Fetches an ExampleMod file (a workflow or AGENTS.md), by file name, to write over the mod's copy (see
    /// <see cref="ExampleModSync"/>); null leaves those files alone. Never used with <paramref name="check"/>:
    /// they change upstream independently of the mod, so they must not make <c>sync --check</c> fail in CI.
    /// </param>
    public static int Run(RepoLayout repo, bool check, bool force = false, Func<string, string>? downloadExampleModFile = null)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        // Evaluating the project would need the SDK package, which may not be published yet when
        // this runs in CI, so generated files always use the default Assets/ location.
        var assetsDir = repo.StaticProperties().AssetsDir;
        var writer = new GeneratedFileWriter(check);

        writer.Write(repo.VersionsPropsFile, VersionsPropsGenerator.Generate(table));
        writer.Write(repo.VersionSelectionFile, VersionSelectionGenerator.Generate(table));
        var loadFoldersPath = Path.Combine(assetsDir, "LoadFolders.xml");
        var currentLoadFolders = !force && File.Exists(loadFoldersPath) ? File.ReadAllText(loadFoldersPath) : null;
        writer.Write(loadFoldersPath, LoadFoldersGenerator.Generate(table, currentLoadFolders));

        // The README is updated first, so a version table inside the description section is current.
        string? readme = null;
        if (File.Exists(repo.ReadmeFile))
        {
            readme = File.ReadAllText(repo.ReadmeFile);
            var updated = ReadmeTableGenerator.Replace(readme, table);
            if (updated is not null)
            {
                writer.Write(repo.ReadmeFile, updated);
                readme = updated;
            }
        }

        var aboutPath = Path.Combine(assetsDir, "About", "About.xml");
        if (File.Exists(aboutPath))
        {
            var description = DescriptionFromReadme(readme);
            writer.Write(aboutPath, AboutUpdater.Update(File.ReadAllText(aboutPath), table, ResolvePackageId(repo), description, GitRemote.UpstreamUrl(repo.Root)));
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

        if (!check && downloadExampleModFile is not null)
        {
            ExampleModSync.Sync(repo, writer, downloadExampleModFile);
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
    /// The About.xml description (Unity rich text) from the README's DESCRIPTION section, or null to keep
    /// the one written in About.xml when the README has no such section.
    /// </summary>
    private static string? DescriptionFromReadme(string? readme) =>
        readme is not null && ReadmeDescription.Extract(readme) is { } markdown
            ? ReadmeDescription.ToRimWorld(markdown)
            : null;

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
