using System.CommandLine;
using System.Diagnostics;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class DevCommand
{
    private static readonly Option<string?> Version =
        CommonOptions.SingleVersion("The game version to build and run. Defaults to defaultVersion in versions.json.");

    private static readonly Option<BuildConfiguration> Configuration = CommonOptions.Configuration(BuildConfiguration.Debug);

    private static readonly Option<bool> NoDeploy = new("--no-deploy")
    {
        Description = "Do not copy the build into the game's Mods folder.",
    };

    private static readonly Option<bool> NoLaunch = new("--no-launch")
    {
        Description = "Build and deploy, but do not start the game.",
    };

    private static readonly Option<bool> NoTail = new("--no-tail")
    {
        Description = "Do not stream Player.log after starting the game.",
    };

    private static readonly Option<bool> NoQuickTest = new("--no-quicktest")
    {
        Description = "Start the game normally instead of with -quicktest.",
    };

    private static readonly Option<bool> KillRunning = new("--kill-running")
    {
        Description = "Close a running instance of the game first. Without it, a running game is an error, since it locks the mod's assemblies.",
    };

    private static readonly Argument<string[]> GameArguments = new("game-arguments")
    {
        Description = "Extra arguments for the game, after --. Example: rim-mod-tool dev -- -savedatafolder=Saves/Test",
        Arity = ArgumentArity.ZeroOrMore,
    };

    public static Command Create() =>
        new Command("dev", "Build one game version, deploy it, start the game, and stream its log.")
            .With(Version, Configuration, NoDeploy, NoLaunch, NoTail, CommonOptions.Refs, NoQuickTest, KillRunning, CommonOptions.Dotnet, GameArguments)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var version = result.GetValue(Version) is { } requested ? table.Get(requested) : table.Default;
        var deploy = !result.GetValue(NoDeploy);
        var launch = !result.GetValue(NoLaunch);
        var gameDirectory = LocalPaths.FindInstallDir(repo.LocalPathsFile, version.Version);
        if (gameDirectory is null && launch)
        {
            throw new ToolException(
                $"Could not find a {version.Version} install. Run rim-mod-tool setup, or set GameDir for {version.Version} in LocalPaths.props.");
        }

        var executable = gameDirectory is null ? null : GamePaths.ResolveExecutable(version, gameDirectory);
        if (executable is null && launch)
        {
            throw new ToolException($"Could not find the game executable under {gameDirectory}.");
        }

        // A running game locks the deployed assemblies (on Windows) and would not pick up the new build anyway.
        if (executable is not null)
        {
            StopRunningGame(executable, result.GetValue(KillRunning));
        }

        // Pass the install that is launched, so the build deploys to it (and, with --refs Auto, compiles
        // against it) even when it was found in a Steam library rather than in LocalPaths.props.
        var settings = new BuildSettings(result.GetValue(Configuration), deploy, result.GetValue(CommonOptions.Refs), gameDirectory);
        BuildService.Build(repo, version, CommonOptions.DotnetPath(result), settings);

        if (!launch)
        {
            return 0;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable!,
            WorkingDirectory = gameDirectory!,
            UseShellExecute = false,
        };

        if (!result.GetValue(NoQuickTest))
        {
            startInfo.ArgumentList.Add("-quicktest");
        }

        foreach (var argument in result.GetValue(GameArguments) ?? [])
        {
            startInfo.ArgumentList.Add(argument);
        }

        var launchedAt = DateTime.UtcNow;
        using var process = Process.Start(startInfo)
            ?? throw new ToolException($"Could not start {executable}.");

        Console.WriteLine($"Started {executable} {string.Join(' ', startInfo.ArgumentList)} (PID {process.Id})");

        if (!result.GetValue(NoTail))
        {
            new PlayerLogTail(GamePaths.PlayerLogPath(), launchedAt).Run(() => process.HasExited);
        }

        return 0;
    }

    private static void StopRunningGame(string executable, bool kill)
    {
        var name = Path.GetFileNameWithoutExtension(executable);
        var running = Process.GetProcessesByName(name);
        try
        {
            if (running.Length == 0)
            {
                return;
            }

            var ids = string.Join(", ", running.Select(process => process.Id));
            if (!kill)
            {
                throw new ToolException(
                    $"{name} is already running (PID {ids}). Close it, or pass --kill-running to close it automatically.");
            }

            Console.WriteLine($"Closing running {name} (PID {ids})...");
            foreach (var process in running)
            {
                process.Kill(entireProcessTree: true);
                if (!process.WaitForExit(TimeSpan.FromSeconds(30)))
                {
                    throw new ToolException($"{name} (PID {process.Id}) did not exit within 30 seconds.");
                }
            }
        }
        finally
        {
            foreach (var process in running)
            {
                process.Dispose();
            }
        }
    }
}

/// <summary>
/// Streams the game's Player.log. Unity rotates the previous run's log to Player-prev.log at
/// startup, so only a log written after <c>launchedAt</c> is followed, and the file is reopened
/// if it is replaced or truncated.
/// </summary>
public sealed class PlayerLogTail(string path, DateTime launchedAt, TextWriter? output = null)
{
    private readonly TextWriter _output = output ?? Console.Out;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);

    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public void Run(Func<bool> hasExited)
    {
        var deadline = DateTime.UtcNow + StartTimeout;
        while (!IsCurrent())
        {
            if (hasExited() || DateTime.UtcNow > deadline)
            {
                _output.WriteLine($"warning: no new log appeared at {path}");
                return;
            }

            Thread.Sleep(Poll);
        }

        _output.WriteLine($"Tailing {path} (Ctrl+C to stop)");

        var position = 0L;
        var pending = string.Empty;
        while (true)
        {
            var exited = hasExited();
            (position, pending) = ReadNew(position, pending);
            if (exited)
            {
                if (pending.Length > 0)
                {
                    _output.WriteLine(pending);
                }

                return;
            }

            Thread.Sleep(Poll);
        }
    }

    /// <summary>True when the log exists and was written by this launch, not left over from the previous one.</summary>
    private bool IsCurrent()
    {
        try
        {
            var info = new FileInfo(path);
            // Allow for coarse file-system timestamps.
            return info.Exists && info.LastWriteTimeUtc >= launchedAt.AddSeconds(-2);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private const int HeadLength = 64;

    /// <summary>The first bytes of the file as last read; if they change, the file was rewritten.</summary>
    private byte[] _head = [];

    private (long Position, string Pending) ReadNew(long position, string pending)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length < position || !HeadMatches(stream))
            {
                // Truncated or replaced: start over from the beginning of the new content.
                position = 0;
                pending = string.Empty;
                _head = [];
            }

            if (stream.Length == position)
            {
                return (position, pending);
            }

            stream.Position = position;
            using var reader = new StreamReader(stream, leaveOpen: true);
            var text = pending + reader.ReadToEnd();
            position = stream.Position;
            RememberHead(stream);

            var lastNewline = text.LastIndexOf('\n');
            if (lastNewline < 0)
            {
                return (position, text);
            }

            _output.Write(text[..(lastNewline + 1)].Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal));
            return (position, text[(lastNewline + 1)..]);
        }
        catch (FileNotFoundException)
        {
            _head = [];
            return (0, string.Empty);
        }
        catch (IOException)
        {
            return (position, pending);
        }
    }

    private bool HeadMatches(FileStream stream)
    {
        if (_head.Length == 0)
        {
            return true;
        }

        if (stream.Length < _head.Length)
        {
            return false;
        }

        var current = new byte[_head.Length];
        stream.Position = 0;
        stream.ReadExactly(current);
        return current.AsSpan().SequenceEqual(_head);
    }

    private void RememberHead(FileStream stream)
    {
        if (_head.Length >= HeadLength || stream.Length <= _head.Length)
        {
            return;
        }

        _head = new byte[(int)Math.Min(HeadLength, stream.Length)];
        stream.Position = 0;
        stream.ReadExactly(_head);
    }
}
