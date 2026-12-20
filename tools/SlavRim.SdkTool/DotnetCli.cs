using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.SdkTool;

/// <summary>Runs dotnet and manages the NuGet global packages folder.</summary>
internal sealed class DotnetCli(string dotnet, string workingDirectory)
{
    public string Executable => dotnet;

    /// <summary>Runs dotnet with its output on the console; throws on failure.</summary>
    public void Run(params string[] arguments) => RunIn(workingDirectory, arguments);

    public void RunIn(string directory, params string[] arguments)
    {
        var exitCode = ProcessRunner.Run(dotnet, arguments, directory);
        if (exitCode != 0)
        {
            throw new ToolException($"'dotnet {string.Join(' ', arguments)}' failed with exit code {exitCode}.");
        }
    }

    /// <summary>Runs dotnet with its output captured, shown only on failure; returns the output.</summary>
    public string RunQuiet(params string[] arguments)
    {
        var (exitCode, output, error) = ProcessRunner.Capture(dotnet, arguments, workingDirectory);
        if (exitCode != 0)
        {
            throw new ToolException($"'dotnet {string.Join(' ', arguments)}' failed with exit code {exitCode}:{Environment.NewLine}{output}{error}".TrimEnd());
        }

        return output;
    }

    public (int ExitCode, string Output, string Error) Capture(params string[] arguments) =>
        ProcessRunner.Capture(dotnet, arguments, workingDirectory);

    public string GlobalPackagesFolder()
    {
        var (exitCode, output, error) = Capture("nuget", "locals", "global-packages", "--list");
        return (exitCode == 0 ? ParseGlobalPackagesFolder(output) : null)
            ?? throw new ToolException($"Could not find the global packages folder: {(exitCode == 0 ? output : error).Trim()}");
    }

    /// <summary>Parses the output of <c>dotnet nuget locals global-packages --list</c>.</summary>
    internal static string? ParseGlobalPackagesFolder(string output)
    {
        const string prefix = "global-packages:";
        var line = output.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        var path = line?[prefix.Length..].Trim();
        return string.IsNullOrEmpty(path) ? null : path;
    }

    /// <summary>Removes one version of the packages from the global packages folder.</summary>
    public void RemoveCached(IEnumerable<string> packageIds, string version, bool quiet = false)
    {
        var globalPackages = GlobalPackagesFolder();
        foreach (var id in packageIds)
        {
            var directory = Path.Combine(globalPackages, id.ToLowerInvariant(), version.ToLowerInvariant());
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
                if (!quiet)
                {
                    Console.WriteLine($"Removed cached {id} {version}");
                }
            }
        }
    }

    /// <summary>Stops the build servers, so no MSBuild node keeps an old SDK loaded.</summary>
    public void ShutDownBuildServers() => RunQuiet("build-server", "shutdown");
}
