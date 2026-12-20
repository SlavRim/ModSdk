using System.Xml.Linq;
using SlavRim.ModTool.Cli;

namespace SlavRim.SdkTool;

/// <summary>The SlavRim.ModSdk repository: found by walking up to ModSDK.slnx.</summary>
internal sealed record SdkRepo(string Root)
{
    public const string SolutionFile = "ModSDK.slnx";

    /// <summary>The packages mods use, by package id: what a local pack puts in the feed.</summary>
    public IReadOnlyDictionary<string, string> Packages { get; } = new Dictionary<string, string>
    {
        ["SlavRim.ModSdk"] = Path.Combine(Root, "src", "SlavRim.ModSdk", "SlavRim.ModSdk.csproj"),
        ["SlavRim.ModTool"] = Path.Combine(Root, "tools", "SlavRim.ModTool", "SlavRim.ModTool.csproj"),
    };

    /// <summary>Every package a release publishes, by package id: <see cref="Packages"/> and this tool.</summary>
    public IReadOnlyDictionary<string, string> ReleasePackages => new Dictionary<string, string>(Packages)
    {
        ["SlavRim.SdkTool"] = Path.Combine(Root, "tools", "SlavRim.SdkTool", "SlavRim.SdkTool.csproj"),
    };

    public static SdkRepo Find(string? explicitRoot)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            var root = Path.GetFullPath(explicitRoot);
            return File.Exists(Path.Combine(root, SolutionFile))
                ? new SdkRepo(root)
                : throw new ToolException($"{root} is not the SDK repository: it has no {SolutionFile}.");
        }

        for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
            {
                return new SdkRepo(directory.FullName);
            }
        }

        throw new ToolException($"Could not find {SolutionFile} in {Environment.CurrentDirectory} or above; run inside the SDK repository or pass --repo.");
    }

    /// <summary>The version in Version.props, or null.</summary>
    public string? VersionPropsVersion()
    {
        var path = Path.Combine(Root, "Version.props");
        if (!File.Exists(path))
        {
            return null;
        }

        var version = XDocument.Load(path).Descendants("Version").FirstOrDefault()?.Value.Trim();
        return string.IsNullOrEmpty(version) ? null : version;
    }
}
