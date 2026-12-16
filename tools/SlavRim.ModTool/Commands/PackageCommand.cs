using System.CommandLine;
using System.IO.Compression;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Models;
using SlavRim.ModTool.Packaging;

namespace SlavRim.ModTool.Commands;

public static class PackageCommand
{
    private static readonly Option<string?> Artifacts = new("--artifacts")
    {
        Description = "Folder with the built <version>/ folders. Defaults to build/<ModName>.",
        HelpName = "PATH",
    };

    private static readonly Option<string?> Output = new("--output")
    {
        Description = "The zip to write. Defaults to build/<ModName>.zip.",
        HelpName = "FILE",
    };

    private static readonly Option<bool> AllowMissing = new("--allow-missing")
    {
        Description = "Package even if some game versions were not built (they are left out, with a warning).",
    };

    private static readonly Option<bool> Build = new("--build")
    {
        Description = "Build every game version in Release with NuGet references first, as publish does.",
    };

    public static Command Create() =>
        new Command("package", "Zip the mod with every built game version, ready to distribute. Fails if a non-experimental version was not built, or was built in Debug.")
            .With(Build, Artifacts, Output, AllowMissing, CommonOptions.AllowExperimental, CommonOptions.Dotnet)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var dotnet = CommonOptions.DotnetPath(result);
        var allowExperimental = result.GetValue(CommonOptions.AllowExperimental);
        if (result.GetValue(Build))
        {
            foreach (var version in table.Versions)
            {
                try
                {
                    BuildService.Build(repo, version, dotnet, BuildService.Distribution);
                }
                catch (ToolException exception) when (allowExperimental && version.Experimental)
                {
                    Console.Error.WriteLine($"warning: {exception.Message} Game {version.Version} is experimental; continuing.");
                }
            }
        }

        var properties = repo.Properties(dotnet);
        var artifacts = ResolvePath(repo.Root, result.GetValue(Artifacts)) ?? properties.ModOutputDir;
        var output = ResolvePath(repo.Root, result.GetValue(Output)) ?? Path.Combine(properties.ModBuildDir, $"{properties.ModName}.zip");
        var allowMissing = result.GetValue(AllowMissing);

        var stageRoot = Path.Combine(Path.GetTempPath(), "slavrim-mod-package-" + Guid.NewGuid().ToString("N"));
        try
        {
            var staged = ModStager.Stage(
                properties,
                table,
                artifacts,
                Path.Combine(stageRoot, properties.ModName),
                version => allowMissing || (allowExperimental && version.Experimental));

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            if (File.Exists(output))
            {
                File.Delete(output);
            }

            ZipFile.CreateFromDirectory(stageRoot, output, CompressionLevel.Optimal, includeBaseDirectory: false);
            Console.WriteLine($"Packaged {properties.ModName}: {string.Join(", ", staged.Included)} -> {output}");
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

    private static string? ResolvePath(string root, string? path) =>
        path is null ? null : Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
}
