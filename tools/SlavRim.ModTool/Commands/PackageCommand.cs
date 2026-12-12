using System.IO.Compression;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class PackageCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var artifacts = ResolvePath(repo, cli.Get("artifacts") ?? "artifacts");
        var output = ResolvePath(repo, cli.Get("output") ?? "ExampleMod.zip");

        if (!Directory.Exists(artifacts))
        {
            Directory.CreateDirectory(artifacts);
        }

        var stageRoot = Path.Combine(Path.GetTempPath(), "slavrim-mod-package-" + Guid.NewGuid().ToString("N"));
        var stageMod = Path.Combine(stageRoot, repo.ModName);
        var built = new List<string>();

        try
        {
            Directory.CreateDirectory(stageMod);
            CopyDirectory(repo.AssetsDir, stageMod);

            foreach (var version in table.Versions)
            {
                var source = Path.Combine(artifacts, $"mod-{version.Version}");
                if (!Directory.Exists(source))
                {
                    source = Path.Combine(artifacts, version.Version);
                }

                if (!Directory.Exists(source))
                {
                    Console.Error.WriteLine($"warning: no artifact for game {version.Version}");
                    continue;
                }

                CopyDirectory(source, Path.Combine(stageMod, version.Version));
                built.Add(version.Version);
            }

            if (File.Exists(output))
            {
                File.Delete(output);
            }

            ZipFile.CreateFromDirectory(stageRoot, output, CompressionLevel.Optimal, includeBaseDirectory: false);
            Console.WriteLine($"Packaged {repo.ModName}: {string.Join(", ", built)} -> {output}");
            return 0;
        }
        finally
        {
            if (Directory.Exists(stageRoot))
            {
                Directory.Delete(stageRoot, recursive: true);
            }
        }
    }

    private static string ResolvePath(RepoLayout repo, string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(repo.Root, path));

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
