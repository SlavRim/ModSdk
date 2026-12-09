using System.Diagnostics;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class DevCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var version = cli.Get("version") is { } requested
            ? table.Versions.FirstOrDefault(candidate => string.Equals(candidate.Version, requested, StringComparison.OrdinalIgnoreCase))
              ?? throw new InvalidOperationException($"Version {requested} is not defined in versions.json.")
            : table.Default;

        var dotnet = DotnetLocator.Resolve(cli.Get("dotnet"));
        var release = cli.Has("release");
        var deploy = !cli.Has("no-deploy");
        var useLocalRefs = !cli.Has("nuget-refs") && version.LocalRefsSupported;

        BuildService.Build(repo, version, dotnet, release, deploy, useLocalRefs);

        if (cli.Has("no-launch"))
        {
            return 0;
        }

        var gameDirectory = LocalPaths.FindInstallDir(repo.LocalPathsFile, version.Version)
            ?? throw new InvalidOperationException(
                $"Could not find a {version.Version} install. Run setup or add a RimWorldInstall item to LocalPaths.props.");

        var executable = GamePaths.ResolveExecutable(version, gameDirectory)
            ?? throw new InvalidOperationException($"Could not find the game executable under {gameDirectory}.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("-quicktest");

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {executable}.");

        Console.WriteLine($"Started {executable} (PID {process.Id})");

        if (!cli.Has("no-tail"))
        {
            TailLog(process);
        }

        return 0;
    }

    private static void TailLog(Process process)
    {
        var path = GamePaths.PlayerLogPath();
        for (var attempt = 0; attempt < 40 && !File.Exists(path); attempt++)
        {
            Thread.Sleep(250);
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"warning: log file not found at {path}");
            return;
        }

        Console.WriteLine($"Tailing {path} (Ctrl+C to stop)");

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        while (!process.HasExited)
        {
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                Console.WriteLine(line);
            }

            Thread.Sleep(500);
        }

        string? remaining;
        while ((remaining = reader.ReadLine()) is not null)
        {
            Console.WriteLine(remaining);
        }
    }
}
