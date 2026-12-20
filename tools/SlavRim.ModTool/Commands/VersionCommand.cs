using System.CommandLine;
using System.Text.RegularExpressions;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

/// <summary>
/// Releases a mod version: tags HEAD with vX.Y.Z, after checking that X.Y.Z is above every existing
/// vX.Y.Z tag (the remote's included), and pushes the tag. The version is given explicitly, or as
/// major, minor or patch to bump the latest tag.
/// </summary>
public static partial class VersionCommand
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
                confirm: result.GetValue(Yes) ? _ => true : AskOnConsole));

    /// <param name="confirm">
    /// Asked yes/no questions before anything is tagged: whether to push the current branch when no branch of
    /// the remote has the commit, and whether to go on despite warnings (a no cancels). Defaults to asking on the console.
    /// </param>
    public static int Run(RepoLayout repo, string requested, string? remote = null, bool push = true, Func<string, bool>? confirm = null)
    {
        // Reject a bad argument before touching git.
        if (ParseBump(requested) is null && ParseVersion(requested) is null)
        {
            throw new ToolException($"Version must be X.Y.Z (for example 1.2.3 or v1.2.3), major, minor or patch, not '{requested}'.");
        }

        if (Git(repo.Root, "rev-parse", "--is-inside-work-tree").ExitCode != 0)
        {
            throw new ToolException($"{repo.Root} is not in a git repository.");
        }

        if (Git(repo.Root, "rev-parse", "--verify", "--quiet", "HEAD").ExitCode != 0)
        {
            throw new ToolException("The repository has no commits to tag.");
        }

        remote ??= GitRemote.UpstreamRemote(repo.Root);
        if (push)
        {
            if (Git(repo.Root, "remote", "get-url", remote).ExitCode != 0)
            {
                throw new ToolException($"There is no remote named '{remote}'. Pass --remote NAME, or --no-push to only tag locally.");
            }

            // Tags pushed from elsewhere count too. Existing local tags are kept as they are.
            Console.WriteLine($"Fetching tags from {remote}...");
            GitOrThrow(repo.Root, $"Could not fetch tags from {remote}", "fetch", "--tags", "--quiet", remote);
        }

        var latest = LatestVersion(GitOrThrow(repo.Root, "Could not list tags", "tag", "--list", "v*").Output);
        var version = ResolveVersion(requested, latest);
        var tag = TagName(version);

        var commit = GitOrThrow(repo.Root, "Could not read HEAD", "rev-parse", "--short=12", "HEAD").Output.Trim();

        confirm ??= AskOnConsole;

        var warnings = new List<string>();
        if (Git(repo.Root, "status", "--porcelain").Output.Trim().Length > 0)
        {
            warnings.Add("the working tree has uncommitted changes; they are not part of the tagged commit.");
            Console.WriteLine($"warning: {warnings[^1]}");
        }

        // Answering the push-branch question with yes is the go-ahead; otherwise any warning is asked about.
        var confirmed = false;
        if (push && !OnRemoteBranch(repo.Root, remote))
        {
            var branch = Git(repo.Root, "symbolic-ref", "--quiet", "--short", "HEAD").Output.Trim();
            if (branch.Length == 0)
            {
                warnings.Add($"{commit} (detached HEAD) is not on any branch of {remote}; the release would be a commit no branch has.");
                Console.WriteLine($"warning: {warnings[^1]}");
            }
            else
            {
                var destination = PushDestination(repo.Root, remote, branch);
                Console.WriteLine($"{commit} is not on any branch of {remote}.");
                if (confirm($"Push {branch} to {remote} ({destination}) first?"))
                {
                    var (pushCode, _, pushError) = Git(repo.Root, "push", "--quiet", remote, $"HEAD:{destination}");
                    if (pushCode != 0)
                    {
                        throw new ToolException($"Could not push {branch} to {remote}, so nothing was tagged: {FirstLine(pushError)}");
                    }

                    Console.WriteLine($"Pushed {branch} to {remote}.");
                    confirmed = true;
                }
                else
                {
                    warnings.Add($"{commit} is not on any branch of {remote}; the release would be a commit no branch has.");
                }
            }
        }

        if (push && warnings.Count > 0 && !confirmed && !confirm($"Tag {commit} as {tag} and push it to {remote} anyway?"))
        {
            Console.WriteLine("Cancelled: nothing was tagged.");
            return 1;
        }

        GitOrThrow(repo.Root, $"Could not create {tag}", "tag", tag);
        Console.WriteLine($"Tagged {commit} as {tag}{(latest is null ? "" : $" (previous: {TagName(latest)})")}.");

        if (!push)
        {
            Console.WriteLine($"Not pushed. To publish it: git push {remote} {tag}");
            return 0;
        }

        var (exitCode, _, error) = Git(repo.Root, "push", "--quiet", remote, $"refs/tags/{tag}");
        if (exitCode != 0)
        {
            // Remove the tag again, so the command can simply be run again once the problem is fixed.
            Git(repo.Root, "tag", "--delete", tag);
            throw new ToolException($"Could not push {tag} to {remote}, so the tag was deleted again: {FirstLine(error)}");
        }

        Console.WriteLine($"Pushed {tag} to {remote}.");
        return 0;
    }

    /// <summary>Whether a remote-tracking branch of <paramref name="remote"/> contains HEAD. Call it after fetching.</summary>
    private static bool OnRemoteBranch(string repoRoot, string remote) =>
        Git(repoRoot, "branch", "--remotes", "--contains", "HEAD", "--format=%(refname:short)").Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(branch => branch.StartsWith(remote + "/", StringComparison.Ordinal));

    /// <summary>The branch the current branch tracks on <paramref name="remote"/>, else the branch of the same name there.</summary>
    private static string PushDestination(string repoRoot, string remote, string branch)
    {
        var tracked = Git(repoRoot, "config", "--get", $"branch.{branch}.remote").Output.Trim();
        var merge = Git(repoRoot, "config", "--get", $"branch.{branch}.merge").Output.Trim();
        return tracked == remote && merge.StartsWith("refs/heads/", StringComparison.Ordinal) ? merge : $"refs/heads/{branch}";
    }

    /// <summary>Asks a yes/no question on the console; no is the default. Refuses when input is redirected.</summary>
    private static bool AskOnConsole(string question)
    {
        if (Console.IsInputRedirected)
        {
            throw new ToolException($"No terminal to ask on: \"{question}\" Pass --yes to answer yes.");
        }

        Console.Write($"{question} [y/N] ");
        var answer = Console.ReadLine()?.Trim();
        return answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The version to tag: <paramref name="requested"/> itself, or the latest version bumped by major, minor
    /// or patch. Throws when the result is not above <paramref name="latest"/>.
    /// </summary>
    internal static System.Version ResolveVersion(string requested, System.Version? latest)
    {
        var bump = ParseBump(requested);
        var version = bump is null
            ? ParseVersion(requested) ?? throw new ToolException($"Version must be X.Y.Z (for example 1.2.3 or v1.2.3), major, minor or patch, not '{requested}'.")
            : Bump(latest ?? new System.Version(0, 0, 0), bump.Value);

        if (latest is not null && version <= latest)
        {
            throw new ToolException($"{TagName(version)} is not above the latest version tag, {TagName(latest)}.");
        }

        return version;
    }

    internal enum BumpKind
    {
        Major,
        Minor,
        Patch,
    }

    private static BumpKind? ParseBump(string text) => text.Trim().ToLowerInvariant() switch
    {
        "major" => BumpKind.Major,
        "minor" => BumpKind.Minor,
        "patch" => BumpKind.Patch,
        _ => null,
    };

    internal static System.Version Bump(System.Version version, BumpKind kind) => kind switch
    {
        BumpKind.Major => new System.Version(version.Major + 1, 0, 0),
        BumpKind.Minor => new System.Version(version.Major, version.Minor + 1, 0),
        _ => new System.Version(version.Major, version.Minor, version.Build + 1),
    };

    /// <summary>X.Y.Z or vX.Y.Z, as a three-part version; null for anything else (pre-release suffixes included).</summary>
    internal static System.Version? ParseVersion(string text)
    {
        var match = VersionPattern().Match(text.Trim());
        return match.Success
            ? new System.Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value))
            : null;
    }

    /// <summary>The highest version among tags that are exactly vX.Y.Z (the tags the SDK takes the mod version from).</summary>
    internal static System.Version? LatestVersion(string tagList) =>
        tagList
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(tag => tag.StartsWith('v'))
            .Select(ParseVersion)
            .Where(version => version is not null)
            .Max();

    private static string TagName(System.Version version) => $"v{version.Major}.{version.Minor}.{version.Build}";

    private static string FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "git failed.";

    private static (int ExitCode, string Output, string Error) Git(string workingDirectory, params string[] arguments)
    {
        try
        {
            return ProcessRunner.Capture("git", arguments, workingDirectory);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new ToolException("git was not found. Install git and make sure it is on PATH.");
        }
    }

    private static (int ExitCode, string Output, string Error) GitOrThrow(string workingDirectory, string failure, params string[] arguments)
    {
        var result = Git(workingDirectory, arguments);
        return result.ExitCode == 0 ? result : throw new ToolException($"{failure}: {FirstLine(result.Error)}");
    }

    // Digits only, without leading zeros, as in SemVer; int.Parse then never overflows for sane input.
    [GeneratedRegex(@"^v?(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})$")]
    private static partial Regex VersionPattern();
}
