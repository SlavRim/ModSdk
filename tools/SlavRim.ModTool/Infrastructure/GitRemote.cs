using System.Text.RegularExpressions;

namespace SlavRim.ModTool.Infrastructure;

/// <summary>The web URL of a repository's upstream remote, for About.xml's <c>url</c>.</summary>
public static partial class GitRemote
{
    /// <summary>
    /// The browsable URL of the remote the current branch tracks, or of <c>origin</c> when it tracks none
    /// (or HEAD is detached, as in CI). Null when the folder is not in a git repository, git is not
    /// installed, there is no such remote, or its URL is not a network URL (a local path, for example).
    /// </summary>
    public static string? UpstreamUrl(string repoRoot)
    {
        var url = Git(repoRoot, "remote", "get-url", UpstreamRemote(repoRoot));
        return url is null ? null : ToWebUrl(url);
    }

    /// <summary>
    /// The name of the remote the current branch tracks, or <c>origin</c> when it tracks none, tracks a
    /// local branch, or HEAD is detached. The remote is not checked to exist.
    /// </summary>
    public static string UpstreamRemote(string repoRoot)
    {
        var branch = Git(repoRoot, "symbolic-ref", "--quiet", "--short", "HEAD");
        var remote = (branch is null ? null : Git(repoRoot, "config", "--get", $"branch.{branch}.remote")) ?? "origin";

        // "." means the branch tracks another local branch.
        return remote == "." ? "origin" : remote;
    }

    /// <summary>
    /// Turns a git remote URL into a web URL: scp-like (<c>git@host:owner/repo.git</c>) and
    /// <c>ssh://</c>/<c>git://</c> URLs become <c>https://host/owner/repo</c>, credentials and a trailing
    /// <c>.git</c> are removed. Null for anything that is not a network URL.
    /// </summary>
    public static string? ToWebUrl(string remoteUrl)
    {
        var url = remoteUrl.Trim();

        var scp = ScpLike().Match(url);
        if (scp.Success)
        {
            url = $"https://{scp.Groups["host"].Value}/{scp.Groups["path"].Value}";
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.IsFile || string.IsNullOrEmpty(uri.Host))
        {
            return null;
        }

        var secure = uri.Scheme is "https" or "ssh" or "git" or "git+ssh" or "ssh+git";
        if (!secure && uri.Scheme != "http")
        {
            return null;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        // An ssh port is not the web server's port, so it is only kept for http(s).
        var port = uri.Scheme is "http" or "https" && !uri.IsDefaultPort ? $":{uri.Port}" : string.Empty;
        return $"{(secure ? "https" : "http")}://{uri.Host}{port}{path}";
    }

    private static string? Git(string workingDirectory, params string[] arguments)
    {
        var output = ProcessRunner.TryCaptureOutput("git", arguments, workingDirectory);
        return string.IsNullOrEmpty(output) ? null : output;
    }

    /// <summary><c>[user@]host:path</c>, git's scp-like syntax (no scheme, and not a Windows drive letter).</summary>
    [GeneratedRegex(@"^(?:[^@/\s]+@)?(?<host>[^:/\s]{2,}):(?!//)(?<path>.+)$")]
    private static partial Regex ScpLike();
}
