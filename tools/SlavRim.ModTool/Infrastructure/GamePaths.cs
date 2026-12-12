using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Infrastructure;

public static class GamePaths
{
    public static string PlayerLogPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData",
                "LocalLow",
                "Ludeon Studios",
                "RimWorld by Ludeon Studios",
                "Player.log");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return OperatingSystem.IsMacOS()
            ? Path.Combine(home, "Library", "Logs", "Ludeon Studios", "RimWorld by Ludeon Studios", "Player.log")
            : Path.Combine(home, ".config", "unity3d", "Ludeon Studios", "RimWorld by Ludeon Studios", "Player.log");
    }

    public static string? ResolveExecutable(VersionDefinition version, string gameDirectory)
    {
        var executable = OperatingSystem.IsWindows()
            ? version.Executable
            : OperatingSystem.IsMacOS()
                ? Path.Combine("RimWorld.app", "Contents", "MacOS", "RimWorld")
                : "RimWorldLinux";

        var path = Path.Combine(gameDirectory, executable);
        return File.Exists(path) ? path : null;
    }
}
