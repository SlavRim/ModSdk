using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.SdkTool.Commands;

/// <summary>
/// Publishes an SDK version: checks that the user may push the release tag, runs the tests (<see cref="TestCommand"/>), builds and validates the release
/// packages the way CI does (<see cref="ReleasePack"/>, as pack --release), then tags HEAD with vX.Y.Z and pushes the tag. The tag starts the
/// release workflow, which publishes SlavRim.ModSdk and SlavRim.ModTool to nuget.org.
/// </summary>
public static class PublishCommand
{
    private static readonly Argument<string> Version = new("version")
    {
        Description = "The SDK version to publish: X.Y.Z (a leading v is accepted), which must be above the latest vX.Y.Z tag, " +
                      "or major, minor or patch to add one to that part of the latest tag.",
        HelpName = "VERSION|major|minor|patch",
    };

    private static readonly Option<string?> Remote = new("--remote")
    {
        Description = "The remote to fetch tags from and push the tag to. Defaults to the remote the current branch tracks, then origin.",
        HelpName = "NAME",
    };

    private static readonly Option<bool> DryRun = new("--dry-run")
    {
        Description = "Check access and build and validate the packages, but do not tag or push. Uncommitted changes and missing push access are only warnings.",
    };

    private static readonly Option<bool> Yes = new("--yes", "-y")
    {
        Description = "Answer yes to every question, such as pushing the current branch first when the remote does not have the commit.",
    };

    public static Command Create() =>
        new Command("publish", "Test, validate the SDK and tool like CI does, then tag the current commit with vX.Y.Z and push the tag to start the release.")
            .With(Version, Remote, DryRun, Yes, SdkOptions.Repo, SdkOptions.Dotnet)
            .WithAction(result =>
            {
                var repo = SdkOptions.FindRepo(result);
                var dotnet = new DotnetCli(SdkOptions.DotnetPath(result), repo.Root);
                var releasePack = new ReleasePack(repo, dotnet);
                return Run(
                    repo,
                    result.GetValue(Version)!,
                    result.GetValue(Remote),
                    result.GetValue(DryRun),
                    result.GetValue(Yes) ? _ => true : ReleaseTag.AskOnConsole,
                    version =>
                    {
                        TestCommand.Run(repo, dotnet);
                        releasePack.Run(version);
                    });
            });

    /// <param name="validate">Runs the tests, then builds and validates the release packages at the given version; throws when that fails.</param>
    internal static int Run(SdkRepo repo, string requested, string? remote, bool dryRun, Func<string, bool> confirm, Action<string> validate)
    {
        var plan = ReleaseTag.Prepare(repo.Root, requested, remote);
        var version = plan.Version.ToString(3);
        Console.WriteLine($"Publishing {plan.Tag} from {plan.Commit}{(plan.Latest is null ? "" : $" (previous: {ReleaseTag.TagName(plan.Latest)})")}.");

        // The checks below build the working tree but tag HEAD, so they must be the same. Changes inside the
        // ExampleMod submodule do not matter: it is validated at the commit HEAD points at.
        if (ReleaseTag.HasUncommittedChanges(repo.Root, ignoreDirtySubmodules: true))
        {
            const string message = "the working tree has uncommitted changes. Validation builds the working tree but the tag marks HEAD, " +
                                   "so commit or stash them first.";
            if (!dryRun)
            {
                throw new ToolException(char.ToUpperInvariant(message[0]) + message[1..]);
            }

            Console.WriteLine($"warning: {message}");
        }

        // Refuse before the long validation when the tag could not be pushed anyway.
        var denied = ReleaseTag.CheckPushAccess(plan);
        if (denied is not null)
        {
            var message = $"you cannot push tags to {plan.Remote} ({denied}). Publishing needs write access to the repository: " +
                          "ask a maintainer to publish, or check your credentials.";
            if (!dryRun)
            {
                throw new ToolException(char.ToUpperInvariant(message[0]) + message[1..]);
            }

            Console.WriteLine($"warning: {message}");
        }

        validate(version);
        Console.WriteLine();
        Console.WriteLine($"{plan.Tag} passed validation.");

        if (dryRun)
        {
            Console.WriteLine("Dry run: nothing was tagged or pushed.");
            return 0;
        }

        var exitCode = ReleaseTag.Finish(plan, confirm, ignoreDirtySubmodules: true);
        if (exitCode == 0)
        {
            Console.WriteLine($"The release workflow now publishes {version} to nuget.org and creates the GitHub release.");
        }

        return exitCode;
    }
}
