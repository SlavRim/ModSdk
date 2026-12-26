using System.Diagnostics;

namespace SlavRim.SdkTool;

/// <summary>
/// Replaces the global rim-sdk-tool with a build of this repository. The running executable cannot be
/// uninstalled while it runs, so the packing happens here and the install is left to a detached process
/// that waits for this one to exit.
/// </summary>
internal static class SelfInstall
{
    private const string PackageId = "SlavRim.SdkTool";

    /// <param name="version">The version of the other packages, which this tool shares.</param>
    public static void Run(SdkRepo repo, DotnetCli dotnet, string version)
    {
        var feed = Directory.CreateTempSubdirectory("rim-sdk-tool-").FullName;

        try
        {
            Console.WriteLine($"==> Packing {PackageId} {version}");
            dotnet.Run("pack", repo.ReleasePackages[PackageId], "-c", "Release", $"-p:Version={version}", "-o", feed, "--nologo");
        }
        catch
        {
            Directory.Delete(feed, recursive: true);
            throw;
        }

        Start(dotnet.Executable, feed, version);
        Console.WriteLine();
        Console.WriteLine($"==> rim-sdk-tool {version} installs in the background once this process exits.");
    }

    /// <summary>Starts the detached installer; it removes the feed folder when done.</summary>
    private static void Start(string dotnet, string feed, string version)
    {
        var pid = Environment.ProcessId.ToString();
        var info = new ProcessStartInfo { UseShellExecute = false };

        if (OperatingSystem.IsWindows())
        {
            static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
            info.FileName = "powershell";
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-Command");
            info.ArgumentList.Add(
                $"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; " +
                $"& {Quote(dotnet)} tool uninstall -g {PackageId} | Out-Null; " +
                $"& {Quote(dotnet)} tool install -g {PackageId} --version {Quote(version)} --add-source {Quote(feed)} | Out-Null; " +
                $"Remove-Item -Recurse -Force {Quote(feed)}");
        }
        else
        {
            info.FileName = "sh";
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add(
                "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; " +
                $"\"$2\" tool uninstall -g {PackageId} >/dev/null 2>&1; " +
                $"\"$2\" tool install -g {PackageId} --version \"$4\" --add-source \"$3\" >/dev/null; " +
                "rm -rf \"$3\"");
            info.ArgumentList.Add("sh");
            info.ArgumentList.Add(pid);
            info.ArgumentList.Add(dotnet);
            info.ArgumentList.Add(feed);
            info.ArgumentList.Add(version);
        }

        Process.Start(info);
    }
}
