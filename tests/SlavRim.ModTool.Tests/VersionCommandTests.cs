using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class VersionCommandTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData(" 0.10.0 ", "0.10.0")]
    [InlineData("1.2", null)]
    [InlineData("1.2.3-beta", null)]
    [InlineData("01.2.3", null)]
    [InlineData("V1.2.3", null)]
    [InlineData("patch", null)]
    public void ParseVersion_AcceptsOnlyXYZ(string text, string? expected) =>
        Assert.Equal(expected, VersionCommand.ParseVersion(text)?.ToString());

    [Fact]
    public void LatestVersion_ComparesNumericallyAndIgnoresOtherTags()
    {
        var tags = "v0.9.0\nv0.10.0\nv0.2.11\nv1.0.0-rc.1\nvnext\nrelease-5.0.0\n";

        Assert.Equal("0.10.0", VersionCommand.LatestVersion(tags)?.ToString());
        Assert.Null(VersionCommand.LatestVersion(""));
    }

    [Theory]
    [InlineData("patch", "1.4.8")]
    [InlineData("MINOR", "1.5.0")]
    [InlineData("major", "2.0.0")]
    [InlineData("1.4.8", "1.4.8")]
    [InlineData("v3.0.0", "3.0.0")]
    public void ResolveVersion_BumpsOrTakesAHigherVersion(string requested, string expected) =>
        Assert.Equal(expected, VersionCommand.ResolveVersion(requested, new Version(1, 4, 7)).ToString());

    [Theory]
    [InlineData("1.4.7")]
    [InlineData("1.4.6")]
    [InlineData("0.9.9")]
    public void ResolveVersion_RejectsVersionsNotAboveTheLatest(string requested)
    {
        var error = Assert.Throws<ToolException>(() => VersionCommand.ResolveVersion(requested, new Version(1, 4, 7)));
        Assert.Contains("v1.4.7", error.Message);
    }

    [Theory]
    [InlineData("patch", "0.0.1")]
    [InlineData("minor", "0.1.0")]
    [InlineData("major", "1.0.0")]
    [InlineData("0.0.0", "0.0.0")]
    public void ResolveVersion_StartsFromZeroWithoutTags(string requested, string expected) =>
        Assert.Equal(expected, VersionCommand.ResolveVersion(requested, null).ToString());

    [Fact]
    public void Run_TagsAndPushes()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("tag", "v1.0.0");
        repo.Git("push", "origin", "v1.0.0");
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");

        // No warnings, so nothing is asked.
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "minor", confirm: _ => throw new Xunit.Sdk.XunitException("Asked without warnings.")));

        Assert.Equal(repo.Git("rev-parse", "HEAD"), repo.Git("rev-parse", "v1.1.0^{commit}"));
        Assert.Contains("refs/tags/v1.1.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_ConsidersTagsThatOnlyTheRemoteHas()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("tag", "v2.0.0");
        repo.Git("push", "origin", "v2.0.0");
        repo.Git("tag", "--delete", "v2.0.0");

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.5.0"));
        Assert.Contains("v2.0.0", error.Message);
        Assert.DoesNotContain("v1.5.0", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_NoPush_OnlyTagsLocally()
    {
        using var repo = new GitRepo();
        repo.Commit();

        Assert.Equal(0, VersionCommand.Run(repo.Layout, "patch", push: false));

        Assert.Equal("v0.0.1", repo.Git("tag", "--list"));
        Assert.DoesNotContain("v0.0.1", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_AsksWhenThereAreWarnings_AndTagsNothingOnNo()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");
        repo.Write("change.txt", "uncommitted");

        var questions = new List<string>();
        Assert.Equal(1, VersionCommand.Run(repo.Layout, "1.0.0", confirm: question =>
        {
            questions.Add(question);
            return false;
        }));

        Assert.Single(questions);
        Assert.Contains("v1.0.0", questions[0]);
        Assert.Equal("", repo.Git("tag", "--list"));
        Assert.DoesNotContain("v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_OffersToPushTheBranch_AndPushesBothOnYes()
    {
        using var repo = new GitRepo();
        repo.Commit();

        var questions = new List<string>();
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: question =>
        {
            questions.Add(question);
            return true;
        }));

        // Only the push question: saying yes to it is the go-ahead.
        Assert.Collection(questions, question => Assert.StartsWith($"Push {repo.Branch} to origin", question));
        Assert.Equal(repo.Git("rev-parse", "HEAD"), repo.Git("ls-remote", "origin", $"refs/heads/{repo.Branch}").Split('\t')[0]);
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_PushesTheBranchAfterTheUncommittedWarning_WithoutAskingAgain()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Write("change.txt", "uncommitted");

        var questions = new List<string>();
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: question =>
        {
            questions.Add(question);
            return true;
        }));

        Assert.Single(questions);
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_DecliningTheBranchPush_AsksWhetherToPushTheTagAnyway()
    {
        using var repo = new GitRepo();
        repo.Commit();

        var questions = new List<string>();
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: question =>
        {
            questions.Add(question);
            return question.EndsWith("anyway?");
        }));

        Assert.Equal(2, questions.Count);
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
        Assert.DoesNotContain("refs/heads/", repo.Git("ls-remote", "origin"));
    }

    [Fact]
    public void Run_FailedBranchPush_TagsNothing()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.RejectPushes();

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true));
        Assert.Contains("nothing was tagged", error.Message);
        Assert.Equal("", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_NoPush_DoesNotAsk()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Write("change.txt", "uncommitted");

        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", push: false, confirm: _ => throw new Xunit.Sdk.XunitException("Asked without pushing.")));
        Assert.Equal("v1.0.0", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_DeletesTheTagWhenThePushFails()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");
        repo.RejectPushes();

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true));
        Assert.Contains("so the tag was deleted again", error.Message);
        Assert.Equal("", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_VerifiesBeforeTagging()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");

        var tagsWhenVerified = (string?)null;
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true, verify: _ => tagsWhenVerified = repo.Git("tag", "--list")));

        Assert.Equal("", tagsWhenVerified);
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_FailedVerification_TagsAndPushesNothing()
    {
        using var repo = new GitRepo();
        repo.Commit();

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(
            repo.Layout,
            "1.0.0",
            confirm: _ => throw new Xunit.Sdk.XunitException("Asked after a failed verification."),
            verify: _ => throw new ToolException("Verification failed, so nothing was tagged.")));

        Assert.Contains("nothing was tagged", error.Message);
        Assert.Equal("", repo.Git("tag", "--list"));
        Assert.Equal("", repo.Git("ls-remote", "origin"));
    }

    [Fact]
    public void Run_BadVersion_DoesNotVerify()
    {
        using var repo = new GitRepo();
        repo.Commit();

        Assert.Throws<ToolException>(() => VersionCommand.Run(
            repo.Layout, "1.0", verify: _ => throw new Xunit.Sdk.XunitException("Verified a bad version.")));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)] // --no-push
    [InlineData(true, false, true, false)] // --yes, or no terminal
    [InlineData(true, true, false, false)] // no Workshop item and no --create
    public void CanAskToPublish_OnlyWhenPushingInATerminalWithAWorkshopItem(bool push, bool canAsk, bool hasWorkshopItem, bool expected) =>
        Assert.Equal(expected, VersionCommand.CanAskToPublish(push, canAsk, () => hasWorkshopItem));

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Run_AsksToPublishAfterTheTagIsPushed(bool answer, bool published)
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");

        var verified = false;
        string? remoteTagsWhenAsked = null;
        string? question = null;
        var didPublish = false;
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true, verify: _ => verified = true,
            publish: () => { didPublish = true; return 0; },
            askToPublish: q =>
            {
                Assert.True(verified, "Asked before verification.");
                remoteTagsWhenAsked = repo.Git("ls-remote", "--tags", "origin");
                question = q;
                return answer;
            }));

        Assert.Contains("refs/tags/v1.0.0", remoteTagsWhenAsked);
        Assert.Contains("v1.0.0", question);
        Assert.Equal(published, didPublish);
    }

    [Fact]
    public void Run_DoesNotAskToPublishWhenTaggingIsCancelled()
    {
        using var repo = new GitRepo();
        repo.Commit();

        Assert.Equal(1, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => false,
            publish: () => throw new Xunit.Sdk.XunitException("Published without a tag."),
            askToPublish: _ => throw new Xunit.Sdk.XunitException("Asked without a tag.")));
    }

    [Fact]
    public void Run_DoesNotAskToPublishADirtyTree()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");
        repo.Write("change.txt", "uncommitted");

        // Tagging goes on (confirmed), but the working tree's build is not the tag's, so publishing is not offered.
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true,
            publish: () => throw new Xunit.Sdk.XunitException("Published a dirty tree."),
            askToPublish: _ => throw new Xunit.Sdk.XunitException("Asked with a dirty tree.")));
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_Publish_RunsAfterTheTagIsPushed()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");

        var remoteTagsWhenPublished = (string?)null;
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true, verify: _ => { }, publish: () =>
        {
            remoteTagsWhenPublished = repo.Git("ls-remote", "--tags", "origin");
            return 0;
        }));

        Assert.Contains("refs/tags/v1.0.0", remoteTagsWhenPublished);
    }

    [Fact]
    public void Run_Publish_NotRunWhenTaggingIsCancelled()
    {
        using var repo = new GitRepo();
        repo.Commit();

        // The remote has the commit on no branch: declining to push it, and then the tag, cancels.
        Assert.Equal(1, VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => false,
            publish: () => throw new Xunit.Sdk.XunitException("Published without a tag.")));
    }

    [Fact]
    public void Run_Publish_FailureSaysTheTagIsPushed()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true,
            publish: () => throw new ToolException("Steam is not running.")));

        Assert.Contains("v1.0.0 is tagged and pushed", error.Message);
        Assert.Contains("Steam is not running.", error.Message);
        Assert.Contains("refs/tags/v1.0.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_VerifiesAtTheResolvedVersion()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("tag", "v1.4.7");

        System.Version? verified = null;
        Assert.Equal(0, VersionCommand.Run(repo.Layout, "minor", push: false, verify: version => verified = version));
        Assert.Equal("1.5.0", verified?.ToString());
    }

    [Fact]
    public void Run_Publish_RefusesUncommittedChanges()
    {
        using var repo = new GitRepo();
        repo.Commit();
        repo.Git("push", "--quiet", "origin", "HEAD:refs/heads/main");
        repo.Write("change.txt", "uncommitted");

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", confirm: _ => true,
            verify: _ => throw new Xunit.Sdk.XunitException("Verified a dirty tree."), publish: () => 0));

        Assert.Contains("uncommitted changes", error.Message);
        Assert.Equal("", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_Publish_RejectsNoPush()
    {
        using var repo = new GitRepo();
        repo.Commit();

        var error = Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", push: false, publish: () => 0));
        Assert.Contains("--no-push", error.Message);
        Assert.Equal("", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_RejectsBadVersionsAndUnknownRemotes()
    {
        using var repo = new GitRepo();
        repo.Commit();

        Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0"));
        Assert.Throws<ToolException>(() => VersionCommand.Run(repo.Layout, "1.0.0", remote: "missing"));
        Assert.Equal("", repo.Git("tag", "--list"));
    }

    /// <summary>A TestMod that is a git repository whose origin is a bare repository next to it.</summary>
    private sealed class GitRepo : IDisposable
    {
        private readonly TestMod _mod = new("1.7");
        private readonly string _remote;
        private int _commits;

        public GitRepo()
        {
            _remote = _mod.Root + "-remote.git";
            Run(Path.GetDirectoryName(_remote)!, "init", "--quiet", "--bare", _remote);
            Git("init", "--quiet");
            Git("config", "user.name", "Test");
            Git("config", "user.email", "test@example.invalid");
            Git("config", "commit.gpgsign", "false");
            Git("config", "tag.gpgsign", "false");
            Git("remote", "add", "origin", _remote);
            Layout = RepoLayout.Discover(_mod.Root);
        }

        public string Root => _mod.Root;
        public string Branch => Git("symbolic-ref", "--short", "HEAD");
        public RepoLayout Layout { get; }

        public void Write(string relativePath, string content) => _mod.Write(relativePath, content);

        /// <summary>Makes the remote refuse every push, with a pre-receive hook.</summary>
        public void RejectPushes()
        {
            var hook = Path.Combine(_remote, "hooks", "pre-receive");
            File.WriteAllText(hook, "#!/bin/sh\necho rejected >&2\nexit 1\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        public void Commit()
        {
            _mod.Write("change.txt", (++_commits).ToString());
            Git("add", "-A");
            Git("commit", "--quiet", "-m", $"Commit {_commits}");
        }

        public string Git(params string[] arguments) => Run(_mod.Root, arguments);

        private static string Run(string workingDirectory, params string[] arguments)
        {
            var (exitCode, output, error) = ProcessRunner.Capture("git", arguments, workingDirectory);
            Assert.True(exitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
            return output.Trim();
        }

        public void Dispose()
        {
            // git makes its object files read-only, which stops Directory.Delete on Windows.
            foreach (var directory in new[] { _mod.Root, _remote }.Where(Directory.Exists))
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
            }

            _mod.Dispose();
            try
            {
                Directory.Delete(_remote, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
