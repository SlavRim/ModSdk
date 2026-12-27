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
    [InlineData("agents", "AGENTS.md")]
    [InlineData("AGENTS.md", "AGENTS.md")]
    [InlineData("editorconfig", ".editorconfig")]
    [InlineData("EditorConfig", ".editorconfig")]
    [InlineData("style", ".editorconfig")]
    [InlineData("Style", ".editorconfig")]
    [InlineData(".editorconfig", ".editorconfig")]
    public void Resolve_AcceptsNamesFileNamesAndPaths(string name, string expected) =>
        Assert.Equal([expected], ExampleModSync.Resolve(name));

    [Theory]
    [InlineData("workflows")]
    [InlineData("Workflows")]
    [InlineData(".github/workflows/")]
    public void Resolve_ExpandsTheWorkflowsSet(string name) =>
        Assert.Equal(ExampleModSync.Workflows, ExampleModSync.Resolve(name));

    [Fact]
    public void Resolve_MixesSetsAndFilesWithoutRepeats() =>
        Assert.Equal(
            [ExampleModSync.Build, ExampleModSync.SdkUpdate, ExampleModSync.Agents],
            ExampleModSync.Resolve(["build", "workflows", "agents", "BUILD"]));

    [Fact]
    public void Ignore_CreatesAndRemovesTheIgnoreFiles()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Equal(0, IgnoreCommand.Run(repo, ["workflows"]));
        Assert.True(ExampleModSync.IsIgnored(repo, ExampleModSync.SdkUpdate));
        Assert.True(ExampleModSync.IsIgnored(repo, ExampleModSync.Build));
        Assert.True(File.Exists(mod.PathOf("sdk-update.ignore")));

        Assert.Equal(0, IgnoreCommand.Run(repo, ["agents"]));
        Assert.True(ExampleModSync.IsIgnored(repo, ExampleModSync.Agents));
        Assert.True(File.Exists(mod.PathOf("AGENTS.ignore")));

        Assert.Equal(0, IgnoreCommand.Run(repo, ["editorconfig"]));
        Assert.True(ExampleModSync.IsIgnored(repo, ExampleModSync.EditorConfig));
        Assert.True(File.Exists(mod.PathOf("editorconfig.ignore")));

        // Again is fine.
        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"]));

        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"], remove: true));
        Assert.False(ExampleModSync.IsIgnored(repo, ExampleModSync.Build));
        Assert.True(ExampleModSync.IsIgnored(repo, ExampleModSync.SdkUpdate));
        Assert.Equal(0, IgnoreCommand.Run(repo, ["build"], remove: true));
    }

    [Fact]
    public void Ignore_RejectsAnUnknownWorkflowWithoutChangingAnything()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Throws<ToolException>(() => IgnoreCommand.Run(repo, ["build", "deploy"]));
        Assert.False(ExampleModSync.IsIgnored(repo, ExampleModSync.Build));
    }

    [Fact]
    public void Ignore_ParsesWorkflowsAndRemove()
    {
        var result = ToolCli.CreateRootCommand().Parse("ignore sdk-update build -r");

        Assert.Empty(result.Errors);
        Assert.Equal(["sdk-update", "build"], result.GetValue<string[]>("file")!);
        Assert.True(result.GetValue<bool>("--remove"));
        Assert.NotEmpty(ToolCli.CreateRootCommand().Parse("ignore").Errors);
    }
}
