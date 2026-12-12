using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class SyncVersionsCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var check = cli.Has("check");
        var writer = new GeneratedFileWriter(check);

        writer.Write(repo.VersionsPropsFile, VersionsPropsGenerator.Generate(table));
        writer.Write(repo.VersionSelectionFile, VersionSelectionGenerator.Generate(table));
        writer.Write(Path.Combine(repo.AssetsDir, "LoadFolders.xml"), LoadFoldersGenerator.Generate(table));

        var aboutPath = Path.Combine(repo.AssetsDir, "About", "About.xml");
        if (File.Exists(aboutPath))
        {
            writer.Write(aboutPath, AboutUpdater.Update(File.ReadAllText(aboutPath), table));
        }

        writer.Write(repo.LaunchSettingsExampleFile, LaunchSettingsGenerator.Generate(table));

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

                Console.WriteLine("Run: rim-mod-tool sync-versions");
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
}
