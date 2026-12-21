using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class ExampleModSyncTests
{
    private const string UpstreamAgents = """
        # AGENTS.md

        Run `rim-mod-tool sync`.

        ```powershell
        dotnet build src/ExampleMod.csproj
        dotnet build ExampleMod.slnx -c 1.7_DEBUG
        ```

        - `ExampleMod.slnx` configurations
        - `build/ExampleMod/` — packaged output for ExampleMod.

        """;

    // The local sdk-update copy carries the marker, so the tests behave the same in GitHub Actions.
    private static string Local(string workflow) =>
        $"name: {Path.GetFileNameWithoutExtension(workflow)}\njobs: {{}}\n# workflow_changed=false\n";

    private static string Upstream(string workflow) =>
        $"name: {Path.GetFileNameWithoutExtension(workflow)}\n\non:\n  workflow_dispatch:\n\njobs:\n  run:\n    runs-on: ubuntu-latest\n";

    private static (TestMod Mod, RepoLayout Repo) ModWith(params string[] workflows)
    {
        var mod = new TestMod("1.6");
        foreach (var workflow in workflows)
        {
            mod.Write(ExampleModSync.RelativePath(workflow), Local(workflow));
        }

        return (mod, RepoLayout.Discover(mod.Root));
    }

    private static string Read(RepoLayout repo, string workflow) => File.ReadAllText(ExampleModSync.PathIn(repo, workflow));

    [Fact]
    public void Sync_UpdatesTheWorkflowsTheModHas()
    {
        var (mod, repo) = ModWith(ExampleModSync.SdkUpdate, ExampleModSync.Build);
        using var _ = mod;

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: Upstream));

        Assert.Equal(Upstream(ExampleModSync.SdkUpdate), Read(repo, ExampleModSync.SdkUpdate));
        Assert.Equal(Upstream(ExampleModSync.Build), Read(repo, ExampleModSync.Build));
    }

    [Fact]
    public void Sync_DoesNotAddWorkflowsTheModLacks()
    {
        var (mod, repo) = ModWith(ExampleModSync.Build);
        using var _ = mod;
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: workflow =>
        {
            downloaded.Add(workflow);
            return Upstream(workflow);
        }));

        Assert.Equal([ExampleModSync.Build], downloaded);
        Assert.False(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.SdkUpdate)));
    }

    [Fact]
    public void Sync_KeepsAWorkflowWhenTheDownloadFailsOrIsNotThatWorkflow()
    {
        var (mod, repo) = ModWith(ExampleModSync.SdkUpdate, ExampleModSync.Build);
        using var _ = mod;

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: _ => throw new ToolException("offline")));
        // Each gets the other's content, then an HTML error page.
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: workflow =>
            Upstream(workflow == ExampleModSync.Build ? ExampleModSync.SdkUpdate : ExampleModSync.Build)));
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: _ => "<html>404</html>"));

        Assert.Equal(Local(ExampleModSync.SdkUpdate), Read(repo, ExampleModSync.SdkUpdate));
        Assert.Equal(Local(ExampleModSync.Build), Read(repo, ExampleModSync.Build));
    }

    [Theory]
    [InlineData("sdk-update.yml", "sdk-update.ignore")]
    [InlineData("build.yml", "build.ignore")]
    [InlineData("AGENTS.md", "AGENTS.ignore")]
    public void Sync_KeepsAFileThatHasAnIgnoreFile(string ignored, string ignoreFile)
    {
        var (mod, repo) = ModWith(ExampleModSync.SdkUpdate, ExampleModSync.Build);
        using var _ = mod;
        mod.Write(ExampleModSync.Agents, "# AGENTS.md\n\nlocal\n");
        var local = Read(repo, ignored);
        Assert.Equal(ignoreFile, ExampleModSync.IgnoreFileName(ignored));
        mod.Write(ignoreFile, "");
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: file =>
        {
            downloaded.Add(file);
            return file == ExampleModSync.Agents ? UpstreamAgents : Upstream(file);
        }));

        Assert.Equal(ExampleModSync.Files.Where(file => file != ignored), downloaded);
        Assert.Equal(local, Read(repo, ignored));
        foreach (var synced in ExampleModSync.Workflows.Where(file => file != ignored))
        {
            Assert.Equal(Upstream(synced), Read(repo, synced));
        }
    }

    [Fact]
    public void Sync_LeavesExampleModsOwnFilesAlone()
    {
        var (mod, repo) = ModWith(ExampleModSync.SdkUpdate, ExampleModSync.Build);
        using var _ = mod;
        mod.Write(ExampleModSync.Agents, "# AGENTS.md\n\nlocal\n");
        File.WriteAllText(
            mod.PathOf("src", "TestMod.csproj"),
            "<Project Sdk=\"SlavRim.ModSdk\"><PropertyGroup><ModName>ExampleMod</ModName></PropertyGroup></Project>");
        repo = RepoLayout.Discover(mod.Root);
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: file =>
        {
            downloaded.Add(file);
            return file == ExampleModSync.Agents ? UpstreamAgents : Upstream(file);
        }));

        Assert.Empty(downloaded);
        Assert.Equal(Local(ExampleModSync.SdkUpdate), Read(repo, ExampleModSync.SdkUpdate));
        Assert.Equal(Local(ExampleModSync.Build), Read(repo, ExampleModSync.Build));
        Assert.Equal("# AGENTS.md\n\nlocal\n", Read(repo, ExampleModSync.Agents));
    }

    [Fact]
    public void SyncCheck_IgnoresTheWorkflows()
    {
        var (mod, repo) = ModWith();
        using var _ = mod;
        Assert.Equal(0, SyncCommand.Run(repo, check: false));
        mod.Write(ExampleModSync.RelativePath(ExampleModSync.SdkUpdate), Local(ExampleModSync.SdkUpdate));

        Assert.Equal(0, SyncCommand.Run(repo, check: true, downloadExampleModFile: Upstream));
    }

    [Fact]
    public void ExampleModWorkflows_AreRecognized()
    {
        var workflows = Path.Combine(SdkRepo.ExampleMod, ".github", "workflows");
        if (!Directory.Exists(workflows))
        {
            return; // The submodule is not checked out.
        }

        foreach (var workflow in ExampleModSync.Workflows)
        {
            var text = File.ReadAllText(Path.Combine(workflows, workflow));
            Assert.True(ExampleModSync.LooksLikeWorkflow(text, Path.GetFileNameWithoutExtension(workflow)), workflow);
        }

        Assert.True(ExampleModSync.HandlesWorkflowUpdates(File.ReadAllText(Path.Combine(workflows, ExampleModSync.SdkUpdate))));
        Assert.False(ExampleModSync.HandlesWorkflowUpdates("name: sdk-update\njobs: {}\n"));
    }

    [Fact]
    public void Sync_UpdatesAgentsWithTheModsNames()
    {
        var (mod, repo) = ModWith();
        using var _ = mod;
        mod.Write(ExampleModSync.Agents, "# AGENTS.md\n\nold\n");

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: _ => UpstreamAgents));

        // Without a solution, the lines naming ExampleMod's are dropped. The literal has CRLF where the
        // source is checked out with CRLF (Windows), so both sides are normalized.
        Assert.Equal("""
            # AGENTS.md

            Run `rim-mod-tool sync`.

            ```powershell
            dotnet build src/TestMod.csproj
            ```

            - `build/TestMod/` — packaged output for TestMod.

            """.Replace("\r\n", "\n"), Read(repo, ExampleModSync.Agents).Replace("\r\n", "\n"));
    }

    [Fact]
    public void Sync_NamesTheModsSolutionAndBuildFolderInAgents()
    {
        using var mod = new TestMod("1.6");
        File.WriteAllText(
            mod.PathOf("src", "TestMod.csproj"),
            "<Project Sdk=\"SlavRim.ModSdk\"><PropertyGroup><ModName>Other</ModName></PropertyGroup></Project>");
        mod.Write("TestMod.slnx", "<Solution />");
        var repo = RepoLayout.Discover(mod.Root);

        var adapted = ExampleModSync.AdaptAgents(UpstreamAgents, repo);

        Assert.Contains("dotnet build TestMod.slnx -c 1.7_DEBUG", adapted);
        Assert.Contains("- `TestMod.slnx` configurations", adapted);
        Assert.Contains("dotnet build src/TestMod.csproj", adapted);
        Assert.Contains("- `build/Other/` — packaged output for Other.", adapted);
        Assert.DoesNotContain("ExampleMod", adapted);
    }

    [Fact]
    public void Sync_DoesNotAddAgentsOrUpdateItFromSomethingElse()
    {
        var (mod, repo) = ModWith();
        using var _ = mod;
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: file =>
        {
            downloaded.Add(file);
            return UpstreamAgents;
        }));
        Assert.Empty(downloaded);
        Assert.False(File.Exists(ExampleModSync.PathIn(repo, ExampleModSync.Agents)));

        mod.Write(ExampleModSync.Agents, "# AGENTS.md\n\nlocal\n");
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: _ => "<html>404</html>"));
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadExampleModFile: _ => "# Something else\nrim-mod-tool\n"));
        Assert.Equal("# AGENTS.md\n\nlocal\n", Read(repo, ExampleModSync.Agents));
    }

    [Fact]
    public void ExampleModAgents_IsRecognizedAndKeptAsItIsForExampleMod()
    {
        var path = Path.Combine(SdkRepo.ExampleMod, ExampleModSync.Agents);
        if (!File.Exists(path))
        {
            return; // The submodule is not checked out.
        }

        var text = File.ReadAllText(path);
        Assert.True(ExampleModSync.LooksLikeAgents(text));
        Assert.Equal(text.Replace("\r\n", "\n"), ExampleModSync.AdaptAgents(text, RepoLayout.Discover(SdkRepo.ExampleMod)));
    }
}
