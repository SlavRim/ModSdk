using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class IgnoreCommandTests
{
    [Theory]
    [InlineData("sdk-update", "sdk-update.yml")]
    [InlineData("BUILD", "build.yml")]
    [InlineData("build.yml", "build.yml")]
    [InlineData(".github/workflows/sdk-update.yml", "sdk-update.yml")]
    public void Resolve_AcceptsNamesFileNamesAndPaths(string name, string expected) =>
        Assert.Equal(expected, IgnoreCommand.Resolve(name));

    [Fact]
    public void Ignore_CreatesAndRemovesTheIgnoreFiles()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Equal(0, IgnoreCommand.Run(repo, ["sdk-update", "build"]));
        Assert.True(WorkflowSync.IsIgnored(repo, WorkflowSync.SdkUpdate));
        Assert.True(WorkflowSync.IsIgnored(repo, WorkflowSync.Build));
        Assert.True(File.Exists(mod.PathOf("sdk-update.ignore")));

        // Again is fine.
        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"]));

        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"], remove: true));
        Assert.False(WorkflowSync.IsIgnored(repo, WorkflowSync.Build));
        Assert.True(WorkflowSync.IsIgnored(repo, WorkflowSync.SdkUpdate));
        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"], remove: true));
    }

    [Fact]
    public void Ignore_RejectsAnUnknownWorkflowWithoutChangingAnything()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Throws<ToolException>(() => IgnoreCommand.Run(repo, ["build", "deploy"]));
        Assert.False(WorkflowSync.IsIgnored(repo, WorkflowSync.Build));
    }

    [Fact]
    public void Ignore_ParsesWorkflowsAndRemove()
    {
        var result = ToolCli.CreateRootCommand().Parse("ignore sdk-update build -r");

        Assert.Empty(result.Errors);
        Assert.Equal(["sdk-update", "build"], result.GetValue<string[]>("workflow")!);
        Assert.True(result.GetValue<bool>("--remove"));
        Assert.NotEmpty(ToolCli.CreateRootCommand().Parse("ignore").Errors);
    }
}
