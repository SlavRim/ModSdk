using System.Xml.Linq;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.SdkTool;
using SlavRim.SdkTool.Commands;

namespace SlavRim.SdkTool.Tests;

public class PublishCommandTests
{
    private static readonly Func<string, bool> NoQuestions = question => throw new Xunit.Sdk.XunitException($"Asked: {question}");

    [Fact]
    public void Run_ValidatesThenTagsAndPushes()
    {
        using var repo = new SdkGitRepo();
        string? validated = null;

        Assert.Equal(0, PublishCommand.Run(repo.Repo, "minor", null, dryRun: false, NoQuestions, version =>
        {
            // Nothing is tagged until validation passes.
            Assert.Equal("v0.4.0", repo.Git("tag", "--list"));
            validated = version;
        }));

        Assert.Equal("0.5.0", validated);
        Assert.Equal(repo.Git("rev-parse", "HEAD"), repo.Git("rev-parse", "v0.5.0^{commit}"));
        Assert.Contains("refs/tags/v0.5.0", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_RefusesBeforeValidatingWhenTagsCannotBePushed()
    {
        using var repo = new SdkGitRepo();
        repo.Git("remote", "set-url", "--push", "origin", repo.Root + "-missing.git");

        var error = Assert.Throws<ToolException>(() =>
            PublishCommand.Run(repo.Repo, "patch", null, dryRun: false, NoQuestions, _ => throw new Xunit.Sdk.XunitException("Validated.")));

        Assert.Contains("cannot push tags to origin", error.Message);
        Assert.Equal("v0.4.0", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_RefusesUncommittedChanges()
    {
        using var repo = new SdkGitRepo();
        File.WriteAllText(Path.Combine(repo.Root, "new.txt"), "x");

        var error = Assert.Throws<ToolException>(() =>
            PublishCommand.Run(repo.Repo, "patch", null, dryRun: false, NoQuestions, _ => throw new Xunit.Sdk.XunitException("Validated.")));

        Assert.Contains("uncommitted changes", error.Message);
        Assert.Equal("v0.4.0", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_TagsNothingWhenValidationFails()
    {
        using var repo = new SdkGitRepo();

        var error = Assert.Throws<ToolException>(() =>
            PublishCommand.Run(repo.Repo, "patch", null, dryRun: false, NoQuestions, _ => throw new ToolException("build failed")));

        Assert.Equal("build failed", error.Message);
        Assert.Equal("v0.4.0", repo.Git("tag", "--list"));
        Assert.DoesNotContain("v0.4.1", repo.Git("ls-remote", "--tags", "origin"));
    }

    [Fact]
    public void Run_DryRunValidatesWithWarningsButTagsNothing()
    {
        using var repo = new SdkGitRepo();
        repo.Git("remote", "set-url", "--push", "origin", repo.Root + "-missing.git");
        File.WriteAllText(Path.Combine(repo.Root, "new.txt"), "x");
        var validated = false;

        Assert.Equal(0, PublishCommand.Run(repo.Repo, "1.0.0", null, dryRun: true, NoQuestions, _ => validated = true));

        Assert.True(validated);
        Assert.Equal("v0.4.0", repo.Git("tag", "--list"));
    }

    [Fact]
    public void Run_RejectsVersionsNotAboveTheRemotesLatestTag()
    {
        using var repo = new SdkGitRepo();
        repo.Git("tag", "v0.9.0");
        repo.Git("push", "--quiet", "origin", "v0.9.0");
        repo.Git("tag", "--delete", "v0.9.0");

        var error = Assert.Throws<ToolException>(() =>
            PublishCommand.Run(repo.Repo, "0.5.0", null, dryRun: false, NoQuestions, _ => throw new Xunit.Sdk.XunitException("Validated.")));

        Assert.Contains("v0.9.0", error.Message);
    }

    [Fact]
    public void ExampleNuGetConfig_TakesOnlySlavRimPackagesFromTheFeed()
    {
        var config = XDocument.Parse(ReleasePack.ExampleNuGetConfig("/tmp/feed"));
        var mapping = config.Root!.Element("packageSourceMapping")!.Elements("packageSource")
            .ToDictionary(source => source.Attribute("key")!.Value, source => source.Element("package")!.Attribute("pattern")!.Value);

        Assert.Equal("SlavRim.*", mapping["release-packages"]);
        Assert.Equal("*", mapping["nuget.org"]);
    }

    /// <summary>An SDK repository (with ModSDK.slnx) tagged v0.4.0 and pushed to a bare origin next to it.</summary>
    private sealed class SdkGitRepo : IDisposable
    {
        private readonly string _remote;

        public SdkGitRepo()
        {
            Root = Directory.CreateTempSubdirectory("sdk-publish-test-").FullName;
            _remote = Root + "-remote.git";
            Run(Path.GetDirectoryName(_remote)!, "init", "--quiet", "--bare", _remote);
            Git("init", "--quiet");
            Git("config", "user.name", "Test");
            Git("config", "user.email", "test@example.invalid");
            Git("config", "commit.gpgsign", "false");
            Git("config", "tag.gpgsign", "false");
            Git("remote", "add", "origin", _remote);

            File.WriteAllText(Path.Combine(Root, SdkRepo.SolutionFile), "<Solution />");
            Git("add", "-A");
            Git("commit", "--quiet", "-m", "Initial");
            Git("tag", "v0.4.0");
            Git("push", "--quiet", "origin", "HEAD:refs/heads/main", "v0.4.0");
            Git("fetch", "--quiet", "origin");
            Repo = SdkRepo.Find(Root);
        }

        public string Root { get; }
        public SdkRepo Repo { get; }

        public string Git(params string[] arguments) => Run(Root, arguments);

        private static string Run(string workingDirectory, params string[] arguments)
        {
            var (exitCode, output, error) = ProcessRunner.Capture("git", arguments, workingDirectory);
            Assert.True(exitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
            return output.Trim();
        }

        public void Dispose()
        {
            foreach (var directory in new[] { Root, _remote }.Where(Directory.Exists))
            {
                // git makes its object files read-only, which stops Directory.Delete on Windows.
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}
