using System.Reflection;
using System.Runtime.InteropServices;
using Steamworks;

namespace SlavRim.ModTool.Workshop;

/// <summary>
/// Points Steamworks.NET's P/Invokes ("steam_api" / "steam_api64") at the redistributable library
/// shipped in the tool's steam/ folder for the current platform.
/// </summary>
public static class SteamNative
{
    private static int _registered;

    public static string LibraryFileName =>
        OperatingSystem.IsWindows()
            ? (Environment.Is64BitProcess ? "steam_api64.dll" : "steam_api.dll")
            : OperatingSystem.IsMacOS()
                ? "libsteam_api.dylib"
                : "libsteam_api.so";

    public static string LibraryPath => Path.Combine(AppContext.BaseDirectory, "steam", LibraryFileName);

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1)
        {
            return;
        }

        NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName is not ("steam_api" or "steam_api64"))
        {
            return IntPtr.Zero;
        }

        return NativeLibrary.TryLoad(LibraryPath, out var handle) ? handle : IntPtr.Zero;
    }
}
