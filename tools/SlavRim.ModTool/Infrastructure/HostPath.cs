using System.Text.RegularExpressions;

namespace SlavRim.ModTool.Infrastructure;

/// <summary>
/// Maps Windows drive paths (E:\dev\RimWorld) onto the current machine, so a LocalPaths.props or
/// --game-dir written on Windows also works under WSL or a Linux sandbox. Mirrors the SDK's Sdk.props.
/// </summary>
public static partial class HostPath
{
    [GeneratedRegex(@"^([A-Za-z]):[\\/]")]
    private static partial Regex WindowsDrivePath();

    /// <summary>
    /// E:\dev\RimWorld becomes /e/dev/RimWorld (a sandbox mount) or /mnt/e/dev/RimWorld (WSL),
    /// whichever drive root exists. Windows, and paths that are not drive paths, are returned as given.
    /// </summary>
    public static string Convert(string path, string? mountRoot = null)
    {
        if (OperatingSystem.IsWindows() || WindowsDrivePath().Match(path) is not { Success: true } match)
        {
            return path;
        }

        var drive = char.ToLowerInvariant(match.Groups[1].Value[0]);
        var rest = path[2..].Replace('\\', '/');
        var root = mountRoot is { Length: > 0 }
            ? $"{mountRoot.TrimEnd('/')}/{drive}"
            : Directory.Exists($"/{drive}") ? $"/{drive}"
            : Directory.Exists($"/mnt/{drive}") ? $"/mnt/{drive}"
            : $"/{drive}";
        return root + rest;
    }
}
