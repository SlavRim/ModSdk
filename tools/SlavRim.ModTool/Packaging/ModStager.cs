using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Packaging;

/// <summary>
/// Assembles the distributable mod folder: Assets/ (without legacy Assemblies folders, as the SDK
/// does) plus each game version's built folder. Only versions in versions.json are included, so
/// output left over from removed versions never ships, and Debug builds are refused.
/// </summary>
public static class ModStager
{
    public sealed record Result(IReadOnlyList<string> Included, IReadOnlyList<string> Missing);

    /// <param name="artifacts">Where the built &lt;version&gt;/ folders are, normally build/&lt;ModName&gt;/.</param>
    /// <param name="allowMissing">Which missing versions are tolerated (with a warning) instead of failing.</param>
    public static Result Stage(
        ModProperties properties,
        VersionTable table,
        string artifacts,
        string destination,
        Func<VersionDefinition, bool> allowMissing)
    {
        if (!Directory.Exists(artifacts))
        {
            throw new ToolException($"No build output at {artifacts}. Build first (rim-mod-tool build -c Release), or pass --build.");
        }

        Directory.CreateDirectory(destination);
        if (Directory.Exists(properties.AssetsDir))
        {
            CopyDirectory(properties.AssetsDir, destination, skipAssembliesFolders: true);
        }

        var included = new List<string>();
        var missing = new List<string>();
        var fatal = new List<string>();
        var debug = new List<string>();

        foreach (var version in table.Versions)
        {
            var source = FindVersionFolder(artifacts, version.Version);
            if (source is null)
            {
                missing.Add(version.Version);
                if (allowMissing(version))
                {
                    Console.Error.WriteLine($"warning: no build of game {version.Version} in {artifacts}; it is left out.");
                }
                else
                {
                    fatal.Add(version.Version);
                }

                continue;
            }

            if (BuiltConfiguration(source) is { } configuration && configuration.EndsWith("_DEBUG", StringComparison.OrdinalIgnoreCase))
            {
                debug.Add($"{version.Version} ({configuration})");
                continue;
            }

            CopyDirectory(source, Path.Combine(destination, version.Version), skipAssembliesFolders: false);
            included.Add(version.Version);
        }

        if (fatal.Count > 0)
        {
            throw new ToolException(
                $"No build of game {string.Join(", ", fatal)} in {artifacts}. Build every version first (rim-mod-tool build -c Release), or pass --build.");
        }

        if (debug.Count > 0)
        {
            throw new ToolException(
                $"Debug builds cannot be distributed: {string.Join(", ", debug)}. Build them with rim-mod-tool build -c Release, or pass --build.");
        }

        return new Result(included, missing);
    }

    private static string? FindVersionFolder(string artifacts, string version)
    {
        var candidate = Path.Combine(artifacts, version);
        return Directory.Exists(Path.Combine(candidate, "Assemblies")) ? candidate : null;
    }

    /// <summary>The configuration recorded in the version's build-info.json, or null when it is missing or unreadable.</summary>
    private static string? BuiltConfiguration(string versionFolder)
    {
        var path = Path.Combine(versionFolder, "build-info.json");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("configuration", out var value) ? value.GetString() : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public static void CopyDirectory(string source, string destination, bool skipAssembliesFolders)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (skipAssembliesFolders && IsInAssembliesFolder(relative))
            {
                continue;
            }

            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static bool IsInAssembliesFolder(string relativePath)
    {
        var segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments[..^1].Any(segment => string.Equals(segment, "Assemblies", StringComparison.OrdinalIgnoreCase));
    }
}
