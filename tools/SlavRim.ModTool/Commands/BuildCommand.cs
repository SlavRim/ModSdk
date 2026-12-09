using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class BuildCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var dotnet = DotnetLocator.Resolve(cli.Get("dotnet"));
        var versions = CommandLineHelpers.ResolveVersions(cli, table);
        var release = cli.Has("release");
        var deploy = cli.Has("deploy");
        var localRefs = cli.Has("local-refs");

        foreach (var version in versions)
        {
            BuildService.Build(repo, version, dotnet, release, deploy, localRefs);
        }

        return 0;
    }
}

public static class BuildService
{
    public static void Build(
        RepoLayout repo,
        VersionDefinition version,
        string dotnet,
        bool release,
        bool deploy,
        bool localRefs)
    {
        var configuration = release ? version.Version : version.Version + "_DEBUG";
        var arguments = new List<string>
        {
            "build",
            repo.ProjectFile,
            "-c",
            configuration,
            $"-p:Deploy={(deploy ? "true" : "false")}",
            $"-p:UseLocalGameAssemblies={(localRefs ? "true" : "false")}",
        };

        var exitCode = ProcessRunner.Run(dotnet, arguments, repo.Root);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Build failed for {configuration} (exit code {exitCode}).");
        }
    }
}
