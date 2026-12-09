using System.Text.Json;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class MatrixCommand
{
    public static int Run(RepoLayout repo, CommandLine cli)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var payload = new
        {
            include = table.Versions
                .Select(version => new { version = version.Version, experimental = version.Experimental })
                .ToArray(),
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = false });
        if (cli.Has("github-output"))
        {
            var output = Environment.GetEnvironmentVariable("GITHUB_OUTPUT")
                ?? throw new InvalidOperationException("GITHUB_OUTPUT is not set.");
            File.AppendAllText(output, $"matrix={json}{Environment.NewLine}");
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }
}
