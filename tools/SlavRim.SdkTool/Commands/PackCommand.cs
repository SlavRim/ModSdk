using System.CommandLine;
using System.Security;
using System.Xml.Linq;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.SdkTool.Commands;

/// <summary>
/// Packs SlavRim.ModSdk and SlavRim.ModTool. By default for local testing: into a local NuGet feed, making
/// every mod on this machine that pins that version use them (the feed is registered as a user-level NuGet
/// source, and the version is replaced in the global packages folder, which NuGet always prefers to any feed).
/// With --release, the packages to publish, checked like CI checks a release (<see cref="ReleasePack"/>).
/// </summary>
public static class PackCommand
{
    public const string DefaultSourceName = "nuget-local";

    public const string ModToolPackageId = "SlavRim.ModTool";

    public static string DefaultFeed => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "nuget-local");

    private static readonly Option<bool> Release = new("--release", "-r")
    {
        Description = "Build the packages to publish: build and test the solution in Release, pack, and validate ExampleMod against " +
                      "the packages, as CI does before a release. Leaves the packages in --output; the local feed and NuGet cache are not touched.",
    };

    private static readonly Option<string?> Version = new("--version")
    {
        Description = "The package version. Locally: defaults to the latest vX.Y.Z tag (the version mods pin), else Version.props. " +
                      "With --release: X.Y.Z, or major, minor or patch to bump the latest tag; defaults to patch.",
        HelpName = "VERSION",
    };

    private static readonly Option<string?> Output = new("--output", "-o")
    {
        Description = "With --release: the folder for the packages. Defaults to artifacts/packages.",
        HelpName = "DIR",
    };

    internal static readonly Option<string> Feed = new("--feed")
    {
        Description = "The local feed folder.",
        DefaultValueFactory = _ => DefaultFeed,
        HelpName = "DIR",
    };

    internal static readonly Option<string> SourceName = new("--source-name")
    {
        Description = "The name to register the feed under in the user-level NuGet config, when it is not registered yet.",
        DefaultValueFactory = _ => DefaultSourceName,
        HelpName = "NAME",
    };

    private static readonly Option<bool> NoTool = new("--no-tool")
    {
        Description = "Do not install the packed tools as the global rim-mod-tool and rim-sdk-tool (or, with --reset, leave the global rim-mod-tool as it is).",
    };

    private static readonly Option<bool> Reset = new("--reset")
    {
        Description = "Instead of packing, remove the version from the feed and the global packages folder, " +
                      "so the next restore gets the published package again, and reinstall an installed global rim-mod-tool from nuget.org.",
    };

    public static Command Create() =>
        new Command("pack", "Pack the SDK and tool into a local NuGet feed (default ~/nuget-local) and make mods pinned to that version use them; " +
                            "with --release, build and validate the packages to publish.")
            .With(Release, Version, Output, Feed, SourceName, NoTool, Reset, SdkOptions.Repo, SdkOptions.Dotnet)
            .WithAction(result =>
            {
                var release = result.GetValue(Release);
                var localOnly = new Option[] { Feed, SourceName, NoTool, Reset }.FirstOrDefault(option => result.GetResult(option) is { Implicit: false });
                if (release && localOnly is not null)
                {
                    throw new ToolException($"{localOnly.Name} is for local packs; it cannot be combined with --release.");
                }

                if (!release && result.GetResult(Output) is { Implicit: false })
                {
                    throw new ToolException("--output is for --release; local packs go to --feed.");
                }

                var repo = SdkOptions.FindRepo(result);
                var dotnet = new DotnetCli(SdkOptions.DotnetPath(result), repo.Root);
                if (release)
                {
                    new ReleasePack(repo, dotnet).Run(ReleaseVersion(repo, result.GetValue(Version)), result.GetValue(Output));
                    return 0;
                }

                var reset = result.GetValue(Reset);
                var installTool = !result.GetValue(NoTool);
                var version = result.GetValue(Version) ?? ResolveVersion(repo);
                var exitCode = Run(
                    repo,
                    dotnet,
                    repo.Packages,
                    ModToolPackageId,
                    "rim-sdk-tool pack --reset",
                    version,
                    result.GetValue(Feed)!,
                    result.GetValue(SourceName)!,
                    installTool,
                    reset);

                // Last, so a locked running executable (Windows) cannot stop the rest.
                if (exitCode == 0 && installTool && !reset)
                {
                    Console.WriteLine();
                    SelfInstall.Run(repo, dotnet, version);
                }

                return exitCode;
            });

    /// <summary>
    /// The version of a release pack: an explicit X.Y.Z as given, else the latest local vX.Y.Z tag bumped by
    /// major, minor or patch (the default).
    /// </summary>
    internal static string ReleaseVersion(SdkRepo repo, string? requested)
    {
        requested ??= "patch";
        if (ReleaseTag.ParseVersion(requested) is { } version)
        {
            return version.ToString(3);
        }

        ReleaseTag.ValidateRequest(requested);
        var latest = ReleaseTag.LatestVersion(ReleaseTag.GitOrThrow(repo.Root, "Could not list tags", "tag", "--list", "v*").Output);
        return ReleaseTag.ResolveVersion(requested, latest).ToString(3);
    }

    /// <summary>
    /// Packs the packages into the local feed and replaces their version in the global packages folder, or with
    /// <paramref name="reset"/> removes them again. <paramref name="toolPackageId"/> is the one installed as a global tool.
    /// </summary>
    /// <param name="undo">The command line that undoes this, for the closing hint.</param>
    internal static int Run(
        SdkRepo repo,
        DotnetCli dotnet,
        IReadOnlyDictionary<string, string> packages,
        string toolPackageId,
        string undo,
        string? version,
        string feed,
        string sourceName,
        bool installTool,
        bool reset)
    {
        version ??= ResolveVersion(repo);
        feed = Path.GetFullPath(feed);

        if (reset)
        {
            foreach (var id in packages.Keys)
            {
                var nupkg = Path.Combine(feed, $"{id}.{version}.nupkg");
                if (File.Exists(nupkg))
                {
                    File.Delete(nupkg);
                }
            }

            dotnet.RemoveCached(packages.Keys, version);
            dotnet.ShutDownBuildServers();
            Console.WriteLine($"Reset {version}. The next restore gets it from nuget.org.");

            if (installTool)
            {
                ReinstallPublishedTool(dotnet, toolPackageId, version);
            }

            return 0;
        }

        Directory.CreateDirectory(feed);
        EnsureSourceRegistered(dotnet, feed, sourceName);

        Console.WriteLine($"Packing {version} into {feed}");
        foreach (var project in packages.Values)
        {
            dotnet.Run("pack", project, "-c", "Release", $"-p:Version={version}", "-o", feed, "--nologo");
        }

        // A NuGet config with only the local feed, so nuget.org (or a repository NuGet.config) never
        // gets the chance to supply its copy of the same version.
        var localOnly = Directory.CreateTempSubdirectory("rim-sdk-tool-");
        try
        {
            var config = Path.Combine(localOnly.FullName, "NuGet.config");
            File.WriteAllText(config, LocalOnlyNuGetConfig(feed));

            dotnet.RemoveCached(packages.Keys, version);

            // Restoring a throwaway project next to that config puts the new packages in the global packages folder.
            var project = Path.Combine(localOnly.FullName, "Seed.csproj");
            File.WriteAllText(project, SeedProject(packages.Keys, version));
            dotnet.RunQuiet("restore", project, "--nologo");

            dotnet.ShutDownBuildServers();

            if (installTool)
            {
                dotnet.Capture("tool", "uninstall", "-g", toolPackageId);
                dotnet.Run("tool", "install", "-g", toolPackageId, "--version", version, "--configfile", config);
            }
        }
        finally
        {
            localOnly.Delete(recursive: true);
        }

        Console.WriteLine();
        Console.WriteLine($"Done: {string.Join(" and ", packages.Keys)} {version} from {feed}.");
        Console.WriteLine($"Every restore of {version} on this machine now uses these builds. Undo with: {undo}");
        return 0;
    }

    /// <summary>
    /// Replaces an installed global tool (likely a local build) with the published one of the version.
    /// Does nothing when the tool is not installed globally.
    /// </summary>
    private static void ReinstallPublishedTool(DotnetCli dotnet, string packageId, string version)
    {
        var (exitCode, output, _) = dotnet.Capture("tool", "list", "-g");
        if (exitCode != 0 || !IsGlobalToolInstalled(output, packageId))
        {
            return;
        }

        // Only nuget.org: the user config may list the local feed, and a repository NuGet.config may map SlavRim.* elsewhere.
        var nugetOnly = Directory.CreateTempSubdirectory("rim-sdk-tool-");
        try
        {
            var config = Path.Combine(nugetOnly.FullName, "NuGet.config");
            File.WriteAllText(config,
                """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
                  </packageSources>
                  <packageSourceMapping>
                    <clear />
                  </packageSourceMapping>
                </configuration>
                """);

            dotnet.Capture("tool", "uninstall", "-g", packageId);
            var (installCode, _, installError) = dotnet.Capture("tool", "install", "-g", packageId, "--version", version, "--configfile", config);
            Console.WriteLine(installCode == 0
                ? $"Reinstalled the global {packageId} {version} from nuget.org."
                : $"warning: uninstalled the global {packageId}, but could not install {version} from nuget.org: {ReleaseTag.FirstLine(installError)}");
        }
        finally
        {
            nugetOnly.Delete(recursive: true);
        }
    }

    /// <summary>Whether the output of <c>dotnet tool list -g</c> lists the package.</summary>
    internal static bool IsGlobalToolInstalled(string output, string packageId = ModToolPackageId) =>
        output.Split('\n').Any(line => line.TrimStart().StartsWith(packageId + " ", StringComparison.OrdinalIgnoreCase));

    /// <summary>The latest vX.Y.Z tag without the v, else the version in Version.props.</summary>
    internal static string ResolveVersion(SdkRepo repo)
    {
        var tag = ProcessRunner.TryCaptureOutput("git", ["describe", "--tags", "--abbrev=0", "--match", "v[0-9]*"], repo.Root);
        return VersionFromTag(tag)
            ?? repo.VersionPropsVersion()
            ?? throw new ToolException("Could not determine the package version: no vX.Y.Z tag and no Version.props version. Pass --version.");
    }

    internal static string? VersionFromTag(string? tag) =>
        tag?.Trim() is ['v', .. var rest] && rest.Length > 0 ? rest : null;

    /// <summary>A package source in a NuGet config.</summary>
    internal sealed record NuGetSource(string Name, string Location, bool Disabled);

    /// <summary>What it takes to make the feed an enabled source of a NuGet config.</summary>
    internal enum SourceAction
    {
        /// <summary>The feed is registered and enabled.</summary>
        None,

        /// <summary>The feed is registered under the returned name, but disabled.</summary>
        Enable,

        /// <summary>The feed is not registered: add it under the returned name.</summary>
        Add,
    }

    /// <summary>The package sources of a NuGet config, with relative folders resolved against <paramref name="configDirectory"/>.</summary>
    internal static IReadOnlyList<NuGetSource> ReadSources(string configXml, string configDirectory)
    {
        var root = XDocument.Parse(configXml).Root;
        var disabled = root?.Element("disabledPackageSources")?.Elements("add")
            .Where(add => string.Equals((string?)add.Attribute("value"), "true", StringComparison.OrdinalIgnoreCase))
            .Select(add => (string?)add.Attribute("key"))
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];

        return (root?.Element("packageSources")?.Elements("add") ?? [])
            .Select(add => ((string?)add.Attribute("key"), (string?)add.Attribute("value")))
            .Where(source => !string.IsNullOrWhiteSpace(source.Item1) && !string.IsNullOrWhiteSpace(source.Item2))
            .Select(source => new NuGetSource(source.Item1!, ResolveLocation(source.Item2!, configDirectory), disabled.Contains(source.Item1!)))
            .ToList();
    }

    private static string ResolveLocation(string location, string configDirectory) =>
        location.Contains("://", StringComparison.Ordinal) ? location : Path.GetFullPath(location, configDirectory);

    /// <summary>
    /// Decides how to make <paramref name="feed"/> an enabled source: nothing when it is, enable it when it is
    /// registered but disabled, else add it as <paramref name="sourceName"/>. Throws when that name already
    /// belongs to another source, which must not be taken over.
    /// </summary>
    internal static (SourceAction Action, string Name) PlanSource(IReadOnlyList<NuGetSource> sources, string feed, string sourceName, string config)
    {
        var registered = sources.FirstOrDefault(source => SamePath(source.Location, feed));
        if (registered is not null)
        {
            return (registered.Disabled ? SourceAction.Enable : SourceAction.None, registered.Name);
        }

        var taken = sources.FirstOrDefault(source => string.Equals(source.Name, sourceName, StringComparison.OrdinalIgnoreCase));
        if (taken is not null)
        {
            throw new ToolException($"The NuGet source '{taken.Name}' in {config} is {taken.Location}, not {feed}. " +
                                    $"Pass --feed {taken.Location} to use it, or --source-name with another name to register {feed}.");
        }

        return (SourceAction.Add, sourceName);
    }

    private static bool SamePath(string source, string folder)
    {
        static string Normalize(string path) => path.Trim().TrimEnd('/', '\\').Replace('\\', '/');
        return string.Equals(Normalize(source), Normalize(folder), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The user-level NuGet config. Named explicitly so a repository NuGet.config (such as one copied from
    /// NuGet.config.example) is neither read nor written.
    /// </summary>
    internal static string UserNuGetConfig() =>
        OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NuGet", "NuGet.Config")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "NuGet", "NuGet.Config");

    private static void EnsureSourceRegistered(DotnetCli dotnet, string feed, string sourceName)
    {
        var config = UserNuGetConfig();
        if (!File.Exists(config))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(config)!);
            File.WriteAllText(config,
                """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
                  </packageSources>
                </configuration>
                """);
        }

        var sources = ReadSources(File.ReadAllText(config), Path.GetDirectoryName(config)!);
        var (action, name) = PlanSource(sources, feed, sourceName, config);
        switch (action)
        {
            case SourceAction.Add:
                dotnet.RunQuiet("nuget", "add", "source", feed, "--name", name, "--configfile", config);
                Console.WriteLine($"Registered NuGet source '{name}' -> {feed} in {config}");
                break;
            case SourceAction.Enable:
                dotnet.RunQuiet("nuget", "enable", "source", name, "--configfile", config);
                Console.WriteLine($"Enabled NuGet source '{name}' -> {feed} in {config}");
                break;
        }
    }

    /// <summary>A NuGet config whose only source is the feed.</summary>
    internal static string LocalOnlyNuGetConfig(string feed) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="local" value="{SecurityElement.Escape(feed)}" />
          </packageSources>
          <packageSourceMapping>
            <clear />
          </packageSourceMapping>
        </configuration>
        """;

    internal static string SeedProject(IEnumerable<string> packageIds, string version) =>
        $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
          <ItemGroup>
        {string.Join("\n", packageIds.Select(id => $"    <PackageDownload Include=\"{id}\" Version=\"[{SecurityElement.Escape(version)}]\" />"))}
          </ItemGroup>
        </Project>
        """;
}
