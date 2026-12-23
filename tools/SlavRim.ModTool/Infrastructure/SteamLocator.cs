using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SlavRim.ModTool.Infrastructure;

public static class SteamLocator
{
    private static readonly Regex PathPattern = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex VersionPattern = new(@"^(\d+\.\d+)", RegexOptions.Compiled);

    public static IReadOnlyDictionary<string, string> FindRimWorldInstalls()
    {
        var installs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var library in FindLibraries())
        {
            var candidate = Path.Combine(library, "steamapps", "common", "RimWorld");
            var version = DetectVersion(candidate);
            if (version is not null)
            {
                installs[version] = EnsureTrailingSlash(Path.GetFullPath(candidate));
            }
        }

        return installs;
    }

    public static string? DetectVersion(string directory)
    {
        var versionFile = Path.Combine(HostPath.Convert(directory), "Version.txt");
        if (!File.Exists(versionFile))
        {
            return null;
        }

        var match = VersionPattern.Match(File.ReadAllText(versionFile).Trim());
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string EnsureTrailingSlash(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;

    private static IEnumerable<string> FindLibraries()
    {
        var steamDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (OperatingSystem.IsWindows())
        {
            AddRegistryPath(steamDirectories, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            AddRegistryPath(steamDirectories, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");

            foreach (var baseDirectory in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     })
            {
                if (!string.IsNullOrWhiteSpace(baseDirectory))
                {
                    steamDirectories.Add(Path.Combine(baseDirectory, "Steam"));
                }
            }
        }
        else
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var relative in new[]
                     {
                         Path.Combine(".steam", "steam"),
                         Path.Combine(".local", "share", "Steam"),
                         Path.Combine(".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
                     })
            {
                var directory = Path.Combine(home, relative);
                if (Directory.Exists(directory))
                {
                    steamDirectories.Add(directory);
                }
            }

            if (OperatingSystem.IsMacOS())
            {
                steamDirectories.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
            }
        }

        var libraries = new HashSet<string>(steamDirectories, StringComparer.OrdinalIgnoreCase);
        foreach (var steam in steamDirectories)
        {
            var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
            {
                continue;
            }

            foreach (Match match in PathPattern.Matches(File.ReadAllText(vdf)))
            {
                var library = match.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal);
                libraries.Add(library);
            }
        }

        return libraries.Where(Directory.Exists);
    }

    [SupportedOSPlatform("windows")]
    private static void AddRegistryPath(HashSet<string> directories, RegistryKey root, string subKey, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key?.GetValue(valueName) is string value && !string.IsNullOrWhiteSpace(value))
            {
                directories.Add(value);
            }
        }
        catch
        {
            // Registry is unavailable on non-Windows platforms or locked-down systems.
        }
    }
}
