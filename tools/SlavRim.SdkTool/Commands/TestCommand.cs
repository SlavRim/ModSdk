using System.CommandLine;
using SlavRim.ModTool.Cli;

namespace SlavRim.SdkTool.Commands;

/// <summary>Builds the solution in Release and runs all its tests, as CI does.</summary>
public static class TestCommand
{
    public static Command Create() =>
        new Command("test", "Build the solution in Release and run all its tests, as CI does.")
            .With(SdkOptions.Repo, SdkOptions.Dotnet)
            .WithAction(result =>
            {
                var repo = SdkOptions.FindRepo(result);
                Run(repo, new DotnetCli(SdkOptions.DotnetPath(result), repo.Root));
                return 0;
            });

    /// <summary>Builds the solution in Release, then runs its tests; throws when either fails.</summary>
    internal static void Run(SdkRepo repo, DotnetCli dotnet)
    {
        var solution = Path.Combine(repo.Root, SdkRepo.SolutionFile);

        Console.WriteLine();
        Console.WriteLine("==> Building the solution (Release)");
        dotnet.Run("build", solution, "-c", "Release", "--nologo");

        Console.WriteLine();
        Console.WriteLine("==> Running the tests");
        dotnet.Run("test", solution, "-c", "Release", "--no-build", "--nologo");
    }
}
