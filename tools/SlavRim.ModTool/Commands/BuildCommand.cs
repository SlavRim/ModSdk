using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class BuildCommand
{
    private static readonly Option<string[]> Versions =
        CommonOptions.Versions("Game versions to build (repeatable or comma-separated). Defaults to every version in versions.json.");

    private static readonly Option<BuildConfiguration> Configuration = CommonOptions.Configuration(BuildConfiguration.Debug);

    private static readonly Option<bool> NoDeploy = new("--no-deploy")
    {
        Description = "Do not copy the packaged mod into the game's Mods folder. Deploying is skipped anyway when no GameDir is configured.",
    };

    public static Command Create() =>
        new Command("build", "Build game versions into build/<ModName>/ and deploy them to the game. Output of versions that are not built stays in place.")
            .With(Versions, Configuration, NoDeploy, CommonOptions.Refs, CommonOptions.Dotnet)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var dotnet = CommonOptions.DotnetPath(result);
        var settings = new BuildSettings(result.GetValue(Configuration), Deploy: !result.GetValue(NoDeploy), result.GetValue(CommonOptions.Refs));
        foreach (var version in CommonOptions.ResolveVersions(table, result.GetValue(Versions)))
        {
            BuildService.Build(repo, version, dotnet, settings);
        }

        return 0;
    }
}

public enum BuildConfiguration
{
    Debug,
    Release,
}

public enum ReferenceSource
{
    Auto,
    Local,
    NuGet,
}

/// <param name="GameDir">Overrides the GameDir from LocalPaths.props, so the build deploys to and compiles against this install.</param>
public sealed record BuildSettings(BuildConfiguration Configuration, bool Deploy, ReferenceSource Refs, string? GameDir = null);

public static class BuildService
{
    public static string Configuration(VersionDefinition version, BuildConfiguration configuration) =>
        configuration == BuildConfiguration.Release ? version.Version : version.Version + "_DEBUG";

    /// <summary>The release settings used for distribution: no deploy, NuGet references for a reproducible build.</summary>
    public static readonly BuildSettings Distribution = new(BuildConfiguration.Release, Deploy: false, ReferenceSource.NuGet);

    public static void Build(RepoLayout repo, VersionDefinition version, string dotnet, BuildSettings settings)
    {
        var configuration = Configuration(version, settings.Configuration);
        var arguments = new List<string>
        {
            "build",
            repo.ProjectFile,
            "-c",
            configuration,
            $"-p:Deploy={(settings.Deploy ? "true" : "false")}",
        };

        // Auto leaves UseLocalGameAssemblies unset so the SDK decides, exactly as in an IDE build.
        if (settings.Refs != ReferenceSource.Auto)
        {
            arguments.Add($"-p:UseLocalGameAssemblies={(settings.Refs == ReferenceSource.Local ? "true" : "false")}");
        }

        if (settings.GameDir is not null)
        {
            arguments.Add($"-p:GameDir={SteamLocator.EnsureTrailingSlash(settings.GameDir)}");
        }

        Console.WriteLine($"Building {configuration}...");
        var exitCode = ProcessRunner.Run(dotnet, arguments, repo.Root);
        if (exitCode != 0)
        {
            throw new ToolException($"Build failed for {configuration} (exit code {exitCode}).");
        }
    }
}
