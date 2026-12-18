using System.CommandLine;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Cli;

/// <summary>Options shared by several commands. Each instance may belong to many commands.</summary>
public static class CommonOptions
{
    public static readonly Option<DirectoryInfo?> Root = new("--root")
    {
        Description = "The mod folder (the one containing versions.json). Defaults to the nearest parent of the current directory that has one.",
        HelpName = "MOD_FOLDER",
        Recursive = true,
    };

    public static readonly Option<FileInfo?> Dotnet = new("--dotnet")
    {
        Description = "The dotnet executable to run MSBuild with. Defaults to DOTNET_ROOT, the user install, then PATH.",
        HelpName = "PATH",
    };

    public static readonly Option<bool> NoDeploy = new("--no-deploy")
    {
        Description = "Do not copy the packaged mod into the game's Mods folder. Deploying is skipped anyway when no GameDir is configured.",
    };

    /// <summary>Debug builds the 1.7_DEBUG configuration, Release builds 1.7. Each command picks its own default.</summary>
    public static Option<BuildConfiguration> Configuration(BuildConfiguration defaultValue) => new("--configuration", "-c")
    {
        Description = "Debug (for example 1.7_DEBUG) or Release (1.7).",
        DefaultValueFactory = _ => defaultValue,
    };

    public static readonly Option<ReferenceSource> Refs = new("--refs")
    {
        Description = "What to compile against: Auto uses the local game's assemblies when GameDir is the matching install and versions.json allows it, " +
                      "otherwise the Krafs.Rimworld.Ref NuGet package; Local or NuGet forces one.",
        DefaultValueFactory = _ => ReferenceSource.Auto,
    };

    public static readonly Option<bool> AllowExperimental = new("--allow-experimental")
    {
        Description = "Do not fail on problems with versions marked experimental in versions.json.",
    };

    /// <summary>A repeatable, comma-separated list of game versions; empty means every version.</summary>
    public static Option<string[]> Versions(string description) => new("--version")
    {
        Description = description,
        HelpName = "VERSION",
        AllowMultipleArgumentsPerToken = true,
        CustomParser = result => result.Tokens
            .SelectMany(token => token.Value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToArray(),
    };

    /// <summary>A single game version; empty means the default version.</summary>
    public static Option<string?> SingleVersion(string description) => new("--version")
    {
        Description = description,
        HelpName = "VERSION",
    };

    public static RepoLayout Repo(ParseResult result) =>
        RepoLayout.Discover(result.GetValue(Root)?.FullName);

    public static string DotnetPath(ParseResult result) =>
        DotnetLocator.Resolve(result.GetValue(Dotnet)?.FullName);

    public static IReadOnlyList<VersionDefinition> ResolveVersions(VersionTable table, IReadOnlyList<string>? requested)
    {
        if (requested is null || requested.Count == 0)
        {
            return table.Versions;
        }

        return requested
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(table.Get)
            .ToArray();
    }
}
