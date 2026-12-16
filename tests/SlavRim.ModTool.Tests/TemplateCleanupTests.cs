using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class TemplateCleanupTests
{
    private const string ExampleWorkflow = """
        jobs:
          update:
            if: github.repository == 'SlavRim/ExampleMod'
        """;

    [Theory]
    [InlineData("https://github.com/SlavRim/ExampleMod")]
    [InlineData("https://github.com/SlavRim/ExampleMod.git")]
    [InlineData("https://github.com/slavrim/examplemod/")]
    [InlineData("git@github.com:SlavRim/ExampleMod.git")]
    public void ExampleRepository_IsRecognized(string url) =>
        Assert.True(TemplateCleanup.IsExampleRepository(url));

    [Theory]
    [InlineData(null)]
    [InlineData("https://github.com/SomeoneElse/ExampleMod")]
    [InlineData("https://github.com/SlavRim/ExampleModFork")]
    [InlineData("https://github.com/SlavRim/MyMod")]
    public void OtherRepositories_AreNotTheExample(string? url) =>
        Assert.False(TemplateCleanup.IsExampleRepository(url));

    [Fact]
    public void Copy_LosesTheExampleWorkflow()
    {
        using var mod = new TestMod("1.7");
        var path = mod.Write(TemplateCleanup.SdkUpdateWorkflow, ExampleWorkflow);
        var build = mod.Write(Path.Combine(".github", "workflows", "build.yml"));

        Assert.Equal(path, TemplateCleanup.RemoveExampleOnlyFiles(mod.Root, "https://github.com/me/MyMod.git"));
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(build));
    }

    [Fact]
    public void Copy_WithoutGit_LosesTheExampleWorkflow()
    {
        using var mod = new TestMod("1.7");
        var path = mod.Write(TemplateCleanup.SdkUpdateWorkflow, ExampleWorkflow);

        Assert.NotNull(TemplateCleanup.RemoveExampleOnlyFiles(mod.Root, null));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void ExampleRepository_KeepsItsWorkflow()
    {
        using var mod = new TestMod("1.7");
        var path = mod.Write(TemplateCleanup.SdkUpdateWorkflow, ExampleWorkflow);

        Assert.Null(TemplateCleanup.RemoveExampleOnlyFiles(mod.Root, "git@github.com:SlavRim/ExampleMod.git"));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void ModsOwnSdkUpdateWorkflow_IsKept()
    {
        using var mod = new TestMod("1.7");
        var path = mod.Write(TemplateCleanup.SdkUpdateWorkflow, "jobs:\n  update:\n    runs-on: ubuntu-latest\n");

        Assert.Null(TemplateCleanup.RemoveExampleOnlyFiles(mod.Root, "https://github.com/me/MyMod"));
        Assert.True(File.Exists(path));
    }
}
