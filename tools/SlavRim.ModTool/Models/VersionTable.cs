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
        Versions.FirstOrDefault(v => v.Version == DefaultVersion)
        ?? throw new InvalidOperationException($"defaultVersion '{DefaultVersion}' is not in versions.json");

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
        }

        if (!Versions.Any(v => v.Version == DefaultVersion))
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

    public static bool IsValidVersion(string version) =>
        System.Text.RegularExpressions.Regex.IsMatch(version, @"^\d+\.\d+$");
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
