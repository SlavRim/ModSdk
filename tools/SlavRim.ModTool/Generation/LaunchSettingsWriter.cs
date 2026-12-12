using System.Text.Json;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class LaunchSettingsWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static bool Write(RepoLayout repo, VersionTable table, IReadOnlyDictionary<string, string> installs)
    {
        var profiles = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var version in table.Versions)
        {
            if (!installs.TryGetValue(version.Version, out var directory))
            {
                continue;
            }

            if (GamePaths.ResolveExecutable(version, directory) is null)
            {
                continue;
            }

            profiles[$"RimWorld {version.Version}"] = new
            {
                commandName = "Executable",
                executablePath = "dotnet",
                commandLineArgs = $"tool run rim-mod-tool -- dev --version {version.Version}",
            };
        }

        if (profiles.Count == 0)
        {
            return false;
        }

        var content = JsonSerializer.Serialize(new { profiles }, JsonOptions) + Environment.NewLine;
        var current = File.Exists(repo.LaunchSettingsFile)
            ? XmlIo.Normalize(File.ReadAllText(repo.LaunchSettingsFile))
            : null;

        if (string.Equals(current, XmlIo.Normalize(content), StringComparison.Ordinal))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(repo.LaunchSettingsFile)!);
        File.WriteAllText(repo.LaunchSettingsFile, content);
        return true;
    }

    public static bool WriteFromLocalPaths(RepoLayout repo, VersionTable table)
    {
        var installs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var version in table.Versions)
        {
            var directory = LocalPaths.FindInstallDir(repo.LocalPathsFile, version.Version);
            if (directory is not null)
            {
                installs[version.Version] = directory;
            }
        }

        return Write(repo, table, installs);
    }
}
