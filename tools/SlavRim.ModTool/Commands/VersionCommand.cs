using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Commands;

/// <summary>
/// Releases a mod version: tags HEAD with vX.Y.Z, after checking that X.Y.Z is above every existing
/// vX.Y.Z tag (the remote's included) and, unless --no-verify, that the generated files are in sync and
/// every game version builds in release and passes verify; then pushes the tag. The version is given
/// explicitly, or as major, minor or patch to bump the latest tag. See <see cref="ReleaseTag"/>.
/// </summary>
public static class VersionCommand
{
    private static readonly Argument<string> Version = new("version")
    {
        Description = "The mod version to release: X.Y.Z (a leading v is accepted), which must be above the latest vX.Y.Z tag, " +
                      "or major, minor or patch to add one to that part of the latest tag (from 0.0.0 when there is none).",
        HelpName = "VERSION|major|minor|patch",
    };

    private static readonly Option<string?> Remote = new("--remote")
    {
        Description = "The remote to fetch tags from and push the tag to. Defaults to the remote the current branch tracks, then origin.",
        HelpName = "NAME",
    };

    private static readonly Option<bool> NoPush = new("--no-push")
    {
        Description = "Only create the tag locally: do not fetch the remote's tags or push the tag.",
    };

    private static readonly Option<bool> Yes = new("--yes", "-y")
    {
        Description = "Answer yes to every question: push the current branch first when the remote does not have the commit, " +
                      "and push the tag despite uncommitted changes.",
    };

    private static readonly Option<bool> NoVerify = new("--no-verify")
    {
        Description = "Tag without verifying first. By default the generated files must be in sync and every game version " +
                      "must build in release and pass verify, as for publish.",
    };

    public static Command Create() =>
        new Command("version", "Verify the mod, then tag the current commit with vX.Y.Z and push the tag. Give the version, or major, minor or patch to bump the latest vX.Y.Z tag.")
            .With(Version, Remote, NoPush, Yes, NoVerify, CommonOptions.AllowExperimental, CommonOptions.Dotnet)
            .WithAction(result =>
            {
                var repo = CommonOptions.Repo(result);
                var dotnet = CommonOptions.DotnetPath(result);
                var allowExperimental = result.GetValue(CommonOptions.AllowExperimental);
                return Run(
                    repo,
                    result.GetValue(Version)!,
                    result.GetValue(Remote),
                    push: !result.GetValue(NoPush),
                    confirm: result.GetValue(Yes) ? _ => true : ReleaseTag.AskOnConsole,
                    verify: result.GetValue(NoVerify) ? null : () => Verify(repo, dotnet, allowExperimental));
            });

    /// <param name="confirm">
    /// Asked yes/no questions before anything is tagged: whether to push the current branch when no branch of
    /// the remote has the commit, and whether to go on despite warnings (a no cancels). Defaults to asking on the console.
    /// </param>
    /// <param name="verify">
    /// Checks the mod after the version is resolved and before anything is tagged; throws when the check fails.
    /// Null skips the check (--no-verify).
    /// </param>
    public static int Run(
        RepoLayout repo,
        string requested,
        string? remote = null,
        bool push = true,
        Func<string, bool>? confirm = null,
        Action? verify = null)
    {
        var plan = ReleaseTag.Prepare(repo.Root, requested, remote, push);

        if (verify is not null)
        {
            // Refuse before the long build when the tag could not be pushed anyway.
            if (push && ReleaseTag.CheckPushAccess(plan) is { } denied)
            {
                throw new ToolException($"You cannot push tags to {plan.Remote} ({denied}), so nothing was verified or tagged. " +
                                        "Check your credentials, or pass --no-push to only tag locally.");
            }

            if (ReleaseTag.HasUncommittedChanges(repo.Root))
            {
                Console.WriteLine("warning: the working tree has uncommitted changes. Verification builds the working tree, but the tag marks HEAD.");
            }

            Console.WriteLine($"Verifying before tagging {plan.Tag}...");
            verify();
            Console.WriteLine();
            Console.WriteLine($"{plan.Tag} passed verification.");
        }

        return ReleaseTag.Finish(plan, confirm ?? ReleaseTag.AskOnConsole);
    }

    /// <summary>
    /// What publish checks before uploading: the generated version files are in sync, and every game version
    /// builds with the distribution settings and passes verify. Throws when any of it fails.
    /// </summary>
    private static void Verify(RepoLayout repo, string dotnet, bool allowExperimental)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        if (SyncCommand.Run(repo, check: true) != 0)
        {
            throw new ToolException("Generated version files are out of date, so nothing was tagged. Run rim-mod-tool sync, commit, and try again.");
        }

        var options = new ModVerifier.Options(BuildService.Distribution, Build: true, AllowExperimental: allowExperimental);
        if (!ModVerifier.Verify(repo, dotnet, table.Versions, options))
        {
            throw new ToolException("Verification failed, so nothing was tagged. Fix the failures, or pass --no-verify to tag anyway.");
        }
    }

    internal static System.Version ResolveVersion(string requested, System.Version? latest) => ReleaseTag.ResolveVersion(requested, latest);

    internal static System.Version? ParseVersion(string text) => ReleaseTag.ParseVersion(text);

    internal static System.Version? LatestVersion(string tagList) => ReleaseTag.LatestVersion(tagList);
}
