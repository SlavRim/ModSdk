using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlavRim.ModTool.Models;

public sealed class VersionTable
{
    public string DefaultVersion { get; set; } = string.Empty;
    public List<VersionDefinition> Versions { get; set; } = new();

    [JsonIgnore]
    public VersionDefinition Default =>
        Find(DefaultVersion)
        ?? throw new InvalidOperationException($"defaultVersion '{DefaultVersion}' is not in versions.json");

    public VersionDefinition? Find(string version) =>
        Versions.FirstOrDefault(v => string.Equals(v.Version, version, StringComparison.OrdinalIgnoreCase));

    /// <summary>Harmony version used when no version in versions.json states one.</summary>
    public const string FallbackHarmonyVersion = "2.2.*";

    /// <summary>
    /// The Lib.Harmony version for <paramref name="version"/>: its own <c>harmony</c> value, else the one of the
    /// lowest game version that states one, else <see cref="FallbackHarmonyVersion"/>.
    /// </summary>
    public string HarmonyVersionFor(VersionDefinition version) =>
        !string.IsNullOrWhiteSpace(version.Harmony)
            ? version.Harmony.Trim()
            : Versions
                .Where(candidate => !string.IsNullOrWhiteSpace(candidate.Harmony))
                .OrderBy(candidate => VersionDefinition.Parse(candidate.Version))
                .Select(candidate => candidate.Harmony!.Trim())
                .FirstOrDefault()
              ?? FallbackHarmonyVersion;

    public VersionDefinition Get(string version) =>
        Find(version)
        ?? throw new InvalidOperationException(
            $"Version {version} is not defined in versions.json. Defined: {string.Join(", ", Versions.Select(v => v.Version))}.");

    public void Validate()
    {
        if (Versions.Count == 0)
        {
            throw new InvalidOperationException("versions.json has no versions");
        }

        if (Versions.Select(v => v.Version).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Versions.Count)
        {
            throw new InvalidOperationException("versions.json contains duplicate versions");
        }

        foreach (var version in Versions)
        {
            if (!VersionDefinition.IsValidVersion(version.Version))
            {
                throw new InvalidOperationException($"Invalid version '{version.Version}'; expected a value like 1.8");
            }

            if (string.IsNullOrWhiteSpace(version.TargetFramework))
            {
                throw new InvalidOperationException($"Version {version.Version} has no targetFramework");
            }

            if (string.IsNullOrWhiteSpace(version.RefPackage))
            {
                throw new InvalidOperationException($"Version {version.Version} has no refPackage");
            }

            if (string.IsNullOrWhiteSpace(version.Executable))
            {
                throw new InvalidOperationException($"Version {version.Version} has no executable");
            }

            foreach (var entry in version.LoadFolders ?? [])
            {
                if (string.IsNullOrWhiteSpace(entry.Path))
                {
                    throw new InvalidOperationException($"Version {version.Version} has a loadFolders entry with no path");
                }
            }
        }

        if (Find(DefaultVersion) is null)
        {
            throw new InvalidOperationException($"defaultVersion '{DefaultVersion}' is not in versions.json");
        }
    }
}

public sealed class VersionDefinition
{
    public string Version { get; set; } = string.Empty;
    public string TargetFramework { get; set; } = string.Empty;
    public string RefPackage { get; set; } = string.Empty;
    public string Executable { get; set; } = string.Empty;
    public string ManagedSubdir { get; set; } = string.Empty;
    public bool LocalRefsSupported { get; set; }
    public bool Experimental { get; set; }

    /// <summary>Lib.Harmony version (NuGet version range) for this game version; the lowest stated one is used when empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Harmony { get; set; }

    /// <summary>Extra LoadFolders.xml entries for this version, loaded after <c>/</c> and the version folder.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<LoadFolderEntry>? LoadFolders { get; set; }

    public static bool IsValidVersion(string version) =>
        System.Text.RegularExpressions.Regex.IsMatch(version, @"^\d+\.\d+$");

    /// <summary>Parses a game version such as 1.7 for numeric comparison (so 1.10 sorts after 1.9).</summary>
    public static System.Version Parse(string version) =>
        System.Version.TryParse(version, out var parsed) ? parsed : new System.Version(0, 0);
}

/// <summary>A LoadFolders.xml entry: a folder relative to the mod root, optionally loaded only when mods are (not) active.</summary>
public sealed class LoadFolderEntry
{
    public string Path { get; set; } = string.Empty;

    /// <summary>Comma-separated packageIds; the folder loads when any of them is active.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IfModActive { get; set; }

    /// <summary>Comma-separated packageIds; the folder loads when none of them is active.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IfModNotActive { get; set; }
}

public static class VersionTableStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static VersionTable Load(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<VersionTable>(json, JsonOptions)
            ?? throw new InvalidOperationException($"Could not read {path}");
    }

    public static void Save(string path, VersionTable table)
    {
        var json = JsonSerializer.Serialize(table, JsonOptions) + Environment.NewLine;
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }
}
