using System.Text.Json;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class LaunchSettingsGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string Generate(VersionTable table)
    {
        var profiles = new Dictionary<string, LaunchProfile>(StringComparer.Ordinal);
        foreach (var version in table.Versions)
        {
            profiles[$"RimWorld {version.Version}"] = new LaunchProfile(
                "Executable",
                $@"C:\Games\RimWorld {version.Version}\{version.Executable}",
                "-quicktest");
        }

        var payload = new { profiles };
        return JsonSerializer.Serialize(payload, JsonOptions) + Environment.NewLine;
    }

    private sealed record LaunchProfile(string CommandName, string ExecutablePath, string CommandLineArgs);
}
