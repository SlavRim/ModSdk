using System.Text.RegularExpressions;
using SlavRim.ModTool.Cli;

namespace SlavRim.ModTool.Infrastructure;

/// <summary>A release tag about to be created: the version resolved against the existing vX.Y.Z tags.</summary>
public sealed record ReleasePlan(string Root, string Remote, bool Push, Version Version, Version? Latest, string Commit)
{
    public string Tag => ReleaseTag.TagName(Version);
}

/// <summary>
/// Creates vX.Y.Z release tags: resolves the version above every existing vX.Y.Z tag (the remote's included),
/// tags HEAD, and pushes the tag. Used by rim-mod-tool version and rim-sdk-tool publish. Split in two steps,
/// <see cref="Prepare"/> and <see cref="Finish"/>, so a caller can check things in between.
/// </summary>
public static partial class ReleaseTag
{
    /// <summary>Throws unless <paramref name="requested"/> is X.Y.Z, vX.Y.Z, major, minor or patch.</summary>
    public static void ValidateRequest(string requested)
    {
        if (ParseBump(requested) is null && ParseVersion(requested) is null)
        {
            throw new ToolException($"Version must be X.Y.Z (for example 1.2.3 or v1.2.3), major, minor or patch, not '{requested}'.");
        }
    }

    /// <summary>
    /// Checks the repository and remote, fetches the remote's tags when pushing, and resolves the version.
    /// Changes nothing but the local tags the fetch adds.
    /// </summary>
    public static ReleasePlan Prepare(string root, string requested, string? remote = null, bool push = true)
    {
        // Reject a bad argument before touching git.
        ValidateRequest(requested);

        if (Git(root, "rev-parse", "--is-inside-work-tree").ExitCode != 0)
        {
            throw new ToolException($"{root} is not in a git repository.");
        }

        if (Git(root, "rev-parse", "--verify", "--quiet", "HEAD").ExitCode != 0)
        {
            throw new ToolException("The repository has no commits to tag.");
        }

        remote ??= GitRemote.UpstreamRemote(root);
        if (push)
        {
            if (Git(root, "remote", "get-url", remote).ExitCode != 0)
            {
                throw new ToolException($"There is no remote named '{remote}'. Pass --remote NAME, or --no-push to only tag locally.");
            }

            // Tags pushed from elsewhere count too. Existing local tags are kept as they are.
            Console.WriteLine($"Fetching tags from {remote}...");
            GitOrThrow(root, $"Could not fetch tags from {remote}", "fetch", "--tags", "--quiet", remote);
        }

        var latest = LatestVersion(GitOrThrow(root, "Could not list tags", "tag", "--list", "v*").Output);
        var version = ResolveVersion(requested, latest);
        var commit = GitOrThrow(root, "Could not read HEAD", "rev-parse", "--short=12", "HEAD").Output.Trim();
        return new ReleasePlan(root, remote, push, version, latest, commit);
    }

    /// <summary>Whether the working tree has uncommitted changes, untracked files included.</summary>
    /// <param name="ignoreDirtySubmodules">Ignore changes inside submodules (a moved submodule commit still counts).</param>
    public static bool HasUncommittedChanges(string root, bool ignoreDirtySubmodules = false) =>
        Git(root, ignoreDirtySubmodules
            ? ["status", "--porcelain", "--ignore-submodules=dirty"]
            : ["status", "--porcelain"]).Output.Trim().Length > 0;

    /// <summary>
    /// Whether the remote lets this user push the tag, by a dry-run push: null when it does, else git's reason.
    /// A dry run needs push access to the repository, but the server's own rules (protected tags, hooks)
    /// only apply to a real push.
    /// </summary>
    public static string? CheckPushAccess(ReleasePlan plan)
    {
        var (exitCode, _, error) = Git(plan.Root, "push", "--dry-run", "--quiet", plan.Remote, $"HEAD:refs/tags/{plan.Tag}");
        return exitCode == 0 ? null : FirstLine(error);
    }

    /// <summary>
    /// Asks about anything that needs a decision (uncommitted changes, a commit the remote has on no branch),
    /// then tags HEAD and pushes the tag. Returns 1 when the user cancels.
    /// </summary>
    /// <param name="confirm">
    /// Asked yes/no questions before anything is tagged: whether to push the current branch when no branch of
    /// the remote has the commit, and whether to go on despite warnings (a no cancels).
    /// </param>
    public static int Finish(ReleasePlan plan, Func<string, bool> confirm, bool ignoreDirtySubmodules = false)
    {
        var (root, remote, push, _, latest, commit) = plan;
        var tag = plan.Tag;

        var warnings = new List<string>();
        if (HasUncommittedChanges(root, ignoreDirtySubmodules))
        {
            warnings.Add("the working tree has uncommitted changes; they are not part of the tagged commit.");
            Console.WriteLine($"warning: {warnings[^1]}");
        }

        // Answering the push-branch question with yes is the go-ahead; otherwise any warning is asked about.
        var confirmed = false;
        if (push && !OnRemoteBranch(root, remote))
        {
            var branch = Git(root, "symbolic-ref", "--quiet", "--short", "HEAD").Output.Trim();
            if (branch.Length == 0)
            {
                warnings.Add($"{commit} (detached HEAD) is not on any branch of {remote}; the release would be a commit no branch has.");
                Console.WriteLine($"warning: {warnings[^1]}");
            }
            else
            {
                var destination = PushDestination(root, remote, branch);
                Console.WriteLine($"{commit} is not on any branch of {remote}.");
                if (confirm($"Push {branch} to {remote} ({destination}) first?"))
                {
                    var (pushCode, _, pushError) = Git(root, "push", "--quiet", remote, $"HEAD:{destination}");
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

        GitOrThrow(root, $"Could not create {tag}", "tag", tag);
        Console.WriteLine($"Tagged {commit} as {tag}{(latest is null ? "" : $" (previous: {TagName(latest)})")}.");

        if (!push)
        {
            Console.WriteLine($"Not pushed. To publish it: git push {remote} {tag}");
            return 0;
        }

        var (exitCode, _, error) = Git(root, "push", "--quiet", remote, $"refs/tags/{tag}");
        if (exitCode != 0)
        {
            // Remove the tag again, so the command can simply be run again once the problem is fixed.
            Git(root, "tag", "--delete", tag);
            throw new ToolException($"Could not push {tag} to {remote}, so the tag was deleted again: {FirstLine(error)}");
        }

        Console.WriteLine($"Pushed {tag} to {remote}.");
        return 0;
    }

    /// <summary>Asks a yes/no question on the console; no is the default. Refuses when input is redirected.</summary>
    public static bool AskOnConsole(string question) => AskOnConsole(question, "Pass --yes to answer yes.");

    /// <inheritdoc cref="AskOnConsole(string)"/>
    /// <param name="question">The question, answered with y or n.</param>
    /// <param name="noTerminalHint">What to do instead, told when there is no terminal to ask on.</param>
    public static bool AskOnConsole(string question, string noTerminalHint)
    {
        if (Console.IsInputRedirected)
        {
            throw new ToolException($"No terminal to ask on: \"{question}\" {noTerminalHint}");
        }

        Console.Write($"{question} [y/N] ");
        var answer = Console.ReadLine()?.Trim();
        return answer is not null && (answer.Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Equals("yes", StringComparison.OrdinalIgnoreCase));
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

    /// <summary>
    /// The version to tag: <paramref name="requested"/> itself, or the latest version bumped by major, minor
    /// or patch. Throws when the result is not above <paramref name="latest"/>.
    /// </summary>
    public static Version ResolveVersion(string requested, Version? latest)
    {
        var bump = ParseBump(requested);
        var version = bump is null
            ? ParseVersion(requested) ?? throw new ToolException($"Version must be X.Y.Z (for example 1.2.3 or v1.2.3), major, minor or patch, not '{requested}'.")
            : Bump(latest ?? new Version(0, 0, 0), bump.Value);

        if (latest is not null && version <= latest)
        {
            throw new ToolException($"{TagName(version)} is not above the latest version tag, {TagName(latest)}.");
        }

        return version;
    }

    public enum BumpKind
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

    public static Version Bump(Version version, BumpKind kind) => kind switch
    {
        BumpKind.Major => new Version(version.Major + 1, 0, 0),
        BumpKind.Minor => new Version(version.Major, version.Minor + 1, 0),
        _ => new Version(version.Major, version.Minor, version.Build + 1),
    };

    /// <summary>X.Y.Z or vX.Y.Z, as a three-part version; null for anything else (pre-release suffixes included).</summary>
    public static Version? ParseVersion(string text)
    {
        var match = VersionPattern().Match(text.Trim());
        return match.Success
            ? new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value))
            : null;
    }

    /// <summary>The highest version among tags that are exactly vX.Y.Z.</summary>
    public static Version? LatestVersion(string tagList) =>
        tagList
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(tag => tag.StartsWith('v'))
            .Select(ParseVersion)
            .Where(version => version is not null)
            .Max();

    public static string TagName(Version version) => $"v{version.Major}.{version.Minor}.{version.Build}";

    public static string FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "git failed.";

    public static (int ExitCode, string Output, string Error) Git(string workingDirectory, params string[] arguments)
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

    public static (int ExitCode, string Output, string Error) GitOrThrow(string workingDirectory, string failure, params string[] arguments)
    {
        var result = Git(workingDirectory, arguments);
        return result.ExitCode == 0 ? result : throw new ToolException($"{failure}: {FirstLine(result.Error)}");
    }

    // Digits only, without leading zeros, as in SemVer; int.Parse then never overflows for sane input.
    [GeneratedRegex(@"^v?(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})$")]
    private static partial Regex VersionPattern();
}
