using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Infrastructure;

public static class CommandLineHelpers
{
    public static IReadOnlyList<VersionDefinition> ResolveVersions(CommandLine cli, VersionTable table)
    {
        var requested = cli.GetList("version");
        if (requested.Count == 0)
        {
            return table.Versions;
        }

        var result = new List<VersionDefinition>();
        foreach (var version in requested)
        {
            var definition = table.Versions.FirstOrDefault(existing =>
                string.Equals(existing.Version, version, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Version {version} is not defined in versions.json.");

            result.Add(definition);
        }

        return result;
    }
}
