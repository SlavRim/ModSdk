using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

/// <summary>
/// Releases a mod version: tags HEAD with vX.Y.Z, after checking that X.Y.Z is above every existing
/// vX.Y.Z tag (the remote's included), and pushes the tag. The version is given explicitly, or as
/// major, minor or patch to bump the latest tag. See <see cref="ReleaseTag"/>.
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

    public static Command Create() =>
        new Command("version", "Tag the current commit with vX.Y.Z and push the tag. Give the version, or major, minor or patch to bump the latest vX.Y.Z tag.")
            .With(Version, Remote, NoPush, Yes)
            .WithAction(result => Run(
                CommonOptions.Repo(result),
                result.GetValue(Version)!,
                result.GetValue(Remote),
                push: !result.GetValue(NoPush),
                confirm: result.GetValue(Yes) ? _ => true : ReleaseTag.AskOnConsole));

    /// <param name="confirm">
    /// Asked yes/no questions before anything is tagged: whether to push the current branch when no branch of
    /// the remote has the commit, and whether to go on despite warnings (a no cancels). Defaults to asking on the console.
    /// </param>
    public static int Run(RepoLayout repo, string requested, string? remote = null, bool push = true, Func<string, bool>? confirm = null) =>
        ReleaseTag.Finish(ReleaseTag.Prepare(repo.Root, requested, remote, push), confirm ?? ReleaseTag.AskOnConsole);

    internal static System.Version ResolveVersion(string requested, System.Version? latest) => ReleaseTag.ResolveVersion(requested, latest);

    internal static System.Version? ParseVersion(string text) => ReleaseTag.ParseVersion(text);

    internal static System.Version? LatestVersion(string tagList) => ReleaseTag.LatestVersion(tagList);
}
