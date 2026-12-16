using System.CommandLine;
using System.Text.Json;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

public static class MatrixCommand
{
    private static readonly Option<bool> GitHubOutput = new("--github-output")
    {
        Description = "Append matrix=<json> to the file named by GITHUB_OUTPUT instead of printing it.",
    };

    public static Command Create() =>
        new Command("matrix", "Print the game versions as a GitHub Actions matrix: {\"include\":[{\"version\":\"1.7\",\"experimental\":false},...]}.")
            .With(GitHubOutput)
            .WithAction(Run);

    private static int Run(ParseResult result)
    {
        var repo = CommonOptions.Repo(result);
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        var payload = new
        {
            include = table.Versions
                .Select(version => new { version = version.Version, experimental = version.Experimental })
                .ToArray(),
        };

        var json = JsonSerializer.Serialize(payload);
        if (result.GetValue(GitHubOutput))
        {
            var output = Environment.GetEnvironmentVariable("GITHUB_OUTPUT")
                ?? throw new ToolException("GITHUB_OUTPUT is not set.");
            File.AppendAllText(output, $"matrix={json}{Environment.NewLine}");
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }
}
