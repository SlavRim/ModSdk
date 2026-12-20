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

    private static readonly Option<bool> Publish = new("--publish")
    {
        Description = "After the tag is pushed, publish to the Steam Workshop the build that verification made (with --no-verify, " +
                      "build the tagged commit first). Needs a clean working tree. Takes publish's --change-note, --change-note-file, " +
                      "--create, --sync-metadata, --sync-preview and --visibility. Its inputs are checked before anything is tagged.",
    };

    public static Command Create() =>
        new Command("version", "Verify the mod, then tag the current commit with vX.Y.Z and push the tag (and publish it with --publish). Give the version, or major, minor or patch to bump the latest vX.Y.Z tag.")
            .With([Version, Remote, NoPush, Yes, NoVerify, Publish, .. PublishCommand.WorkshopOptions, CommonOptions.AllowExperimental, CommonOptions.Dotnet])
            .WithAction(result =>
            {
                var repo = CommonOptions.Repo(result);
                var dotnet = CommonOptions.DotnetPath(result);
                var allowExperimental = result.GetValue(CommonOptions.AllowExperimental);
                var verify = !result.GetValue(NoVerify);
                var push = !result.GetValue(NoPush);

                Func<int>? publish = null;
                if (result.GetValue(Publish))
                {
                    if (!push)
                    {
                        // Before Prepare, which would otherwise report something less to the point.
                        throw new ToolException("--publish needs the tag pushed; drop --no-push.");
                    }

                    // Checked before tagging, so a missing Workshop id or bad metadata does not leave a tag behind.
                    // Verification already built and checked every version at the release version, so that output is
                    // uploaded as it is; without verification the tagged commit is built first.
                    var prepared = PublishCommand.Prepare(repo, dotnet, PublishCommand.ReadRequest(result) with { Build = !verify, Verify = false });
                    publish = () => PublishCommand.Run(prepared);
                }
                else if (PublishCommand.WorkshopOptions.FirstOrDefault(option => result.GetResult(option) is { Implicit: false }) is { } stray)
                {
                    throw new ToolException($"{stray.Name} only applies with --publish.");
                }

                return Run(
                    repo,
                    result.GetValue(Version)!,
                    result.GetValue(Remote),
                    push,
                    confirm: result.GetValue(Yes) ? _ => true : ReleaseTag.AskOnConsole,
                    verify: verify ? version => Verify(repo, dotnet, allowExperimental, version) : null,
                    publish: publish);
            });

    /// <param name="confirm">
    /// Asked yes/no questions before anything is tagged: whether to push the current branch when no branch of
    /// the remote has the commit, and whether to go on despite warnings (a no cancels). Defaults to asking on the console.
    /// </param>
    /// <param name="verify">
    /// Checks the mod at the resolved version after it is resolved and before anything is tagged; throws when the
    /// check fails. Null skips the check (--no-verify).
    /// </param>
    /// <param name="publish">
    /// Run once the tag is pushed (--publish); returns its exit code. Null publishes nothing. It may upload the build
    /// <paramref name="verify"/> made, so the working tree must be clean.
    /// </param>
    public static int Run(
        RepoLayout repo,
        string requested,
        string? remote = null,
        bool push = true,
        Func<string, bool>? confirm = null,
        Action<System.Version>? verify = null,
        Func<int>? publish = null)
    {
        if (publish is not null && !push)
        {
            throw new ToolException("--publish needs the tag pushed; drop --no-push.");
        }

        var plan = ReleaseTag.Prepare(repo.Root, requested, remote, push);

        // The build that verification makes, and that publish uploads, is of the working tree; the tag marks HEAD.
        if (publish is not null && ReleaseTag.HasUncommittedChanges(repo.Root))
        {
            throw new ToolException("The working tree has uncommitted changes, so nothing was tagged. --publish uploads the build of " +
                                    "the working tree, which must be the tagged commit: commit or stash them first.");
        }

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
            verify(plan.Version);
            Console.WriteLine();
            Console.WriteLine($"{plan.Tag} passed verification.");
        }

        var exitCode = ReleaseTag.Finish(plan, confirm ?? ReleaseTag.AskOnConsole);
        if (exitCode != 0 || publish is null)
        {
            return exitCode;
        }

        Console.WriteLine();
        Console.WriteLine($"Publishing {plan.Tag}...");
        try
        {
            return publish();
        }
        catch (ToolException exception)
        {
            throw new ToolException($"{plan.Tag} is tagged and pushed, but publishing failed: {exception.Message} " +
                                    "Fix it and run rim-mod-tool publish from the tagged commit.");
        }
    }

    /// <summary>
    /// What publish checks before uploading: the generated version files are in sync, and every game version
    /// builds with the distribution settings and passes verify. Builds at <paramref name="version"/>, which is
    /// not tagged yet, so the output is the release build --publish can upload. Throws when any of it fails.
    /// </summary>
    private static void Verify(RepoLayout repo, string dotnet, bool allowExperimental, System.Version version)
    {
        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        if (SyncCommand.Run(repo, check: true) != 0)
        {
            throw new ToolException("Generated version files are out of date, so nothing was tagged. Run rim-mod-tool sync, commit, and try again.");
        }

        var settings = BuildService.Distribution with { ModVersion = version.ToString(3) };
        var options = new ModVerifier.Options(settings, Build: true, AllowExperimental: allowExperimental);
        if (!ModVerifier.Verify(repo, dotnet, table.Versions, options))
        {
            throw new ToolException("Verification failed, so nothing was tagged. Fix the failures, or pass --no-verify to tag anyway.");
        }
    }

    internal static System.Version ResolveVersion(string requested, System.Version? latest) => ReleaseTag.ResolveVersion(requested, latest);

    internal static System.Version? ParseVersion(string text) => ReleaseTag.ParseVersion(text);

    internal static System.Version? LatestVersion(string tagList) => ReleaseTag.LatestVersion(tagList);
}
