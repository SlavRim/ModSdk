using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class WorkflowSyncTests
{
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
            mod.Write(WorkflowSync.RelativePath(workflow), Local(workflow));
        }

        return (mod, RepoLayout.Discover(mod.Root));
    }

    private static string Read(RepoLayout repo, string workflow) => File.ReadAllText(WorkflowSync.PathIn(repo, workflow));

    [Fact]
    public void Sync_UpdatesTheWorkflowsTheModHas()
    {
        var (mod, repo) = ModWith(WorkflowSync.SdkUpdate, WorkflowSync.Build);
        using var _ = mod;

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: Upstream));

        Assert.Equal(Upstream(WorkflowSync.SdkUpdate), Read(repo, WorkflowSync.SdkUpdate));
        Assert.Equal(Upstream(WorkflowSync.Build), Read(repo, WorkflowSync.Build));
    }

    [Fact]
    public void Sync_DoesNotAddWorkflowsTheModLacks()
    {
        var (mod, repo) = ModWith(WorkflowSync.Build);
        using var _ = mod;
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: workflow =>
        {
            downloaded.Add(workflow);
            return Upstream(workflow);
        }));

        Assert.Equal([WorkflowSync.Build], downloaded);
        Assert.False(File.Exists(WorkflowSync.PathIn(repo, WorkflowSync.SdkUpdate)));
    }

    [Fact]
    public void Sync_KeepsAWorkflowWhenTheDownloadFailsOrIsNotThatWorkflow()
    {
        var (mod, repo) = ModWith(WorkflowSync.SdkUpdate, WorkflowSync.Build);
        using var _ = mod;

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: _ => throw new ToolException("offline")));
        // Each gets the other's content, then an HTML error page.
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: workflow =>
            Upstream(workflow == WorkflowSync.Build ? WorkflowSync.SdkUpdate : WorkflowSync.Build)));
        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: _ => "<html>404</html>"));

        Assert.Equal(Local(WorkflowSync.SdkUpdate), Read(repo, WorkflowSync.SdkUpdate));
        Assert.Equal(Local(WorkflowSync.Build), Read(repo, WorkflowSync.Build));
    }

    [Theory]
    [InlineData("sdk-update.yml", "sdk-update.ignore")]
    [InlineData("build.yml", "build.ignore")]
    public void Sync_KeepsAWorkflowThatHasAnIgnoreFile(string ignored, string ignoreFile)
    {
        var (mod, repo) = ModWith(WorkflowSync.SdkUpdate, WorkflowSync.Build);
        using var _ = mod;
        Assert.Equal(ignoreFile, WorkflowSync.IgnoreFileName(ignored));
        mod.Write(ignoreFile, "");
        var downloaded = new List<string>();

        Assert.Equal(0, SyncCommand.Run(repo, check: false, downloadWorkflow: workflow =>
        {
            downloaded.Add(workflow);
            return Upstream(workflow);
        }));

        var synced = ignored == WorkflowSync.Build ? WorkflowSync.SdkUpdate : WorkflowSync.Build;
        Assert.Equal([synced], downloaded);
        Assert.Equal(Local(ignored), Read(repo, ignored));
        Assert.Equal(Upstream(synced), Read(repo, synced));
    }

    [Fact]
    public void SyncCheck_IgnoresTheWorkflows()
    {
        var (mod, repo) = ModWith();
        using var _ = mod;
        Assert.Equal(0, SyncCommand.Run(repo, check: false));
        mod.Write(WorkflowSync.RelativePath(WorkflowSync.SdkUpdate), Local(WorkflowSync.SdkUpdate));

        Assert.Equal(0, SyncCommand.Run(repo, check: true, downloadWorkflow: Upstream));
    }

    [Fact]
    public void ExampleModWorkflows_AreRecognized()
    {
        var workflows = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ExampleMod", ".github", "workflows");
        if (!Directory.Exists(workflows))
        {
            return; // The submodule is not checked out.
        }

        foreach (var workflow in WorkflowSync.Workflows)
        {
            var text = File.ReadAllText(Path.Combine(workflows, workflow));
            Assert.True(WorkflowSync.LooksLikeWorkflow(text, Path.GetFileNameWithoutExtension(workflow)), workflow);
        }

        Assert.True(WorkflowSync.HandlesWorkflowUpdates(File.ReadAllText(Path.Combine(workflows, WorkflowSync.SdkUpdate))));
        Assert.False(WorkflowSync.HandlesWorkflowUpdates("name: sdk-update\njobs: {}\n"));
    }
}
