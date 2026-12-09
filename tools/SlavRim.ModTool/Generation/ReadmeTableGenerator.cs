using System.Text;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class ReadmeTableGenerator
{
    private const string StartMarker = "<!-- VERSIONS:START -->";
    private const string EndMarker = "<!-- VERSIONS:END -->";

    public static string Replace(string current, VersionTable table)
    {
        var normalized = XmlIo.Normalize(current);
        var start = normalized.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = normalized.IndexOf(EndMarker, StringComparison.Ordinal);

        if (start < 0 || end < start)
        {
            throw new InvalidOperationException(
                $"README.md is missing the {StartMarker} / {EndMarker} markers.");
        }

        var block = new StringBuilder();
        block.AppendLine(StartMarker);
        block.AppendLine("| Configuration | Game | Target framework | Reference package |");
        block.AppendLine("|---|---|---|---|");
        foreach (var version in table.Versions)
        {
            var game = version.Experimental ? $"{version.Version} (experimental)" : version.Version;
            block.AppendLine(
                $"| `{version.Version}` / `{version.Version}_DEBUG` | {game} | `{version.TargetFramework}` | `Krafs.Rimworld.Ref {version.RefPackage}` |");
        }

        block.Append(EndMarker);

        return normalized[..start] + block + normalized[(end + EndMarker.Length)..];
    }
}
