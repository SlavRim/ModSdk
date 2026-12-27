using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class IncludeCommandTests
{
    private const string Agents = "# AGENTS.md\n\nRun `rim-mod-tool sync`.\n\n    dotnet build src/ExampleMod.csproj\n";

    private const string EditorConfig = "root = true\n\n[*.cs]\ncsharp_prefer_braces = false\n";

    private static string Download(string file) => file switch
    {
        ExampleModSync.Agents => Agents,
        ExampleModSync.EditorConfig => EditorConfig,
        _ => $"name: {ExampleModSync.ShortName(file)}\njobs: {{}}\n",
    };

    [Fact]
    public void Include_AddsMissingFilesWithTheModsNames()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Equal(0, IncludeCommand.Run(repo, ["agents", "build"], Download));

        Assert.Equal(
            "# AGENTS.md\n\nRun `rim-mod-tool sync`.\n\n    dotnet build src/TestMod.csproj\n",
            File.ReadAllText(ExampleModSync.PathIn(repo, ExampleModSync.Agents)).Replace("\r\n", "\n"));
        Assert.Equal(Download(ExampleModSync.Build), File.ReadAllText(ExampleModSync.PathIn(repo, ExampleModSync.Build)).Replace("\r\n", "\n"));
        Assert.False(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.SdkUpdate)));
    }

    [Theory]
    [InlineData("editorconfig")]
    [InlineData("style")]
    [InlineData(".editorconfig")]
    public void Include_AddsEditorConfigAsDownloaded(string name)
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Equal(0, IncludeCommand.Run(repo, [name], Download));

        Assert.Equal(EditorConfig, File.ReadAllText(ExampleModSync.PathIn(repo, ExampleModSync.EditorConfig)).Replace("\r\n", "\n"));
        Assert.False(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.Agents)));
    }

    [Fact]
    public void Include_AddsEveryWorkflowForTheWorkflowsSet()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);
        mod.Write(ExampleModSync.RelativePath(ExampleModSync.Build), "name: build\njobs: {}\n# local\n");

        Assert.Equal(0, IncludeCommand.Run(repo, ["workflows"], Download));

        Assert.True(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.SdkUpdate)));
        Assert.Contains("# local", File.ReadAllText(ExampleModSync.PathIn(repo, ExampleModSync.Build)));
        Assert.False(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.Agents)));
    }

    [Fact]
    public void Include_LeavesAnExistingFileAsItIs()
    {
        using var mod = new TestMod("1.6");
        mod.Write(ExampleModSync.Agents, "# AGENTS.md\n\nlocal\n");
        var repo = RepoLayout.Discover(mod.Root);
        var downloaded = new List<string>();

        Assert.Equal(0, IncludeCommand.Run(repo, ["AGENTS.md", "agents"], file =>
        {
            downloaded.Add(file);
            return Download(file);
        }));

        Assert.Empty(downloaded);
        Assert.Equal("# AGENTS.md\n\nlocal\n", File.ReadAllText(ExampleModSync.PathIn(repo, ExampleModSync.Agents)));
    }

    [Fact]
    public void Include_AddsNothingWhenADownloadFailsOrANameIsUnknown()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);

        Assert.Throws<ToolException>(() => IncludeCommand.Run(repo, ["agents", "deploy"], Download));
        Assert.Throws<ToolException>(() => IncludeCommand.Run(repo, ["agents", "build"], file =>
            file == ExampleModSync.Build ? throw new ToolException("offline") : Download(file)));
        Assert.Throws<ToolException>(() => IncludeCommand.Run(repo, ["agents", "build"], file =>
            file == ExampleModSync.Build ? "<html>404</html>" : Download(file)));

        Assert.All(ExampleModSync.Files, file => Assert.False(File.Exists(ExampleModSync.PathIn(repo, file)), file));
    }

    [Fact]
    public void Include_ParsesFiles()
    {
        var result = ToolCli.CreateRootCommand().Parse("include agents workflows");

        Assert.Empty(result.Errors);
        Assert.Equal(["agents", "workflows"], result.GetValue<string[]>("file")!);
        Assert.NotEmpty(ToolCli.CreateRootCommand().Parse("include").Errors);
    }
}
