using System.Diagnostics;

namespace SlavRim.ModTool.Infrastructure;

public static class ProcessRunner
{
    public static int Run(string fileName, IEnumerable<string> arguments, string workingDirectory)
    {
        using var process = Process.Start(CreateStartInfo(fileName, arguments, workingDirectory))
            ?? throw new InvalidOperationException($"Could not start {fileName}.");

        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>Runs a process and returns its exit code and standard output; standard error is returned separately.</summary>
    public static (int ExitCode, string Output, string Error) Capture(string fileName, IEnumerable<string> arguments, string workingDirectory)
    {
        var startInfo = CreateStartInfo(fileName, arguments, workingDirectory);
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {fileName}.");

        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, error.GetAwaiter().GetResult());
    }

    /// <summary>Like <see cref="Capture"/>, but returns null instead of throwing when the executable cannot be started.</summary>
    public static string? TryCaptureOutput(string fileName, IEnumerable<string> arguments, string workingDirectory)
    {
        try
        {
            var (exitCode, output, _) = Capture(fileName, arguments, workingDirectory);
            return exitCode == 0 ? output.Trim() : null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    public static string ResolveOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return fileName;
    }

    private static ProcessStartInfo CreateStartInfo(string fileName, IEnumerable<string> arguments, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }
}
