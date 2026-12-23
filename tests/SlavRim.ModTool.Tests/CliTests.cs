using SlavRim.ModTool.Cli;

namespace SlavRim.ModTool.Tests;

[Collection(EnvironmentCollection.Name)]
public class CliTests
{
    private static System.CommandLine.ParseResult Parse(string commandLine) =>
        ToolCli.CreateRootCommand().Parse(commandLine);

    [Fact]
    public void Versions_AreRepeatableAndCommaSeparated()
    {
        var result = Parse("build --version 1.6,1.7 --version 1.5 -c release");

        Assert.Empty(result.Errors);
        Assert.Equal(["1.6", "1.7", "1.5"], result.GetValue<string[]>("--version")!);
        Assert.Equal(Commands.BuildConfiguration.Release, result.GetValue<Commands.BuildConfiguration>("--configuration"));
    }

    [Theory]
    [InlineData("build", Commands.BuildConfiguration.Debug)]
    [InlineData("dev", Commands.BuildConfiguration.Debug)]
    [InlineData("verify", Commands.BuildConfiguration.Release)]
    public void Configuration_DefaultsPerCommand(string command, Commands.BuildConfiguration expected)
    {
        var result = Parse(command);

        Assert.Empty(result.Errors);
        Assert.Equal(expected, result.GetValue<Commands.BuildConfiguration>("--configuration"));
        Assert.Equal(Commands.ReferenceSource.Auto, result.GetValue<Commands.ReferenceSource>("--refs"));
    }

    [Fact]
    public void Build_DeploysUnlessToldNotTo()
    {
        var result = Parse("build --no-deploy --refs nuget");

        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--no-deploy"));
        Assert.Equal(Commands.ReferenceSource.NuGet, result.GetValue<Commands.ReferenceSource>("--refs"));
        Assert.NotEmpty(Parse("build --deploy").Errors);
    }

    [Fact]
    public void Verify_DeploysLikeBuildUnlessToldNotTo()
    {
        Assert.False(Parse("verify").GetValue<bool>("--no-deploy"));

        var result = Parse("verify --no-deploy");
        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--no-deploy"));
    }

    [Fact]
    public void Publish_VerifiesUnlessToldNotTo()
    {
        Assert.False(Parse("publish").GetValue<bool>("--no-verify"));

        var result = Parse("publish --no-verify --no-build --dry-run");
        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--no-verify"));
    }

    [Fact]
    public void UnknownOptions_AreErrors()
    {
        var result = Parse("build --relase");

        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Dev_PassesArgumentsAfterDoubleDashToTheGame()
    {
        var result = Parse("dev --version 1.6 -- -quicktest -savedatafolder=Test");

        Assert.Empty(result.Errors);
        Assert.Equal("1.6", result.GetValue<string?>("--version"));
        Assert.Equal(["-quicktest", "-savedatafolder=Test"], result.GetValue<string[]>("game-arguments")!);
    }

    [Fact]
    public void Root_IsAcceptedAfterTheCommand()
    {
        var result = Parse("verify --root SomeMod --no-build");

        Assert.Empty(result.Errors);
        Assert.Equal("SomeMod", result.GetValue<DirectoryInfo?>("--root")?.Name);
    }

    [Fact]
    public void Publish_RequiresAReleaseVersionUnlessForced()
    {
        Assert.False(Parse("publish").GetValue<bool>("--force"));

        var result = Parse("publish --force");
        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--force"));
    }

    [Fact]
    public void Publish_SyncsPreviewOnlyWhenAsked()
    {
        Assert.False(Parse("publish").GetValue<bool>("--sync-preview"));

        var result = Parse("publish --sync-preview");
        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--sync-preview"));
    }

    [Fact]
    public void Publish_ParsesSyncAndOnlySync()
    {
        var result = Parse("publish --only-sync --sync");
        Assert.Empty(result.Errors);
        Assert.True(result.GetValue<bool>("--only-sync"));
        Assert.True(result.GetValue<bool>("--sync"));

        Assert.False(Parse("publish").GetValue<bool>("--only-sync"));
        Assert.True(Parse("publish --sync-only").GetValue<bool>("--only-sync"));
        Assert.NotEmpty(Parse("version patch --only-sync").Errors);
        // version always asks what to sync, so it has no --sync.
        Assert.NotEmpty(Parse("version patch --publish --sync").Errors);
    }

    [Fact]
    public void Publish_ParsesVisibility()
    {
        var result = Parse("publish --visibility friendsonly --create");

        Assert.Empty(result.Errors);
        Assert.Equal(Workshop.WorkshopVisibility.FriendsOnly, result.GetValue<Workshop.WorkshopVisibility?>("--visibility"));
    }

    [Fact]
    public void CommandHelp_DoesNotRunTheCommand()
    {
        using var mod = new TestMod("1.6");
        var output = new StringWriter();
        var exitCode = ToolCli.CreateRootCommand()
            .Parse($"sync --help --root \"{mod.Root}\"")
            .Invoke(new System.CommandLine.InvocationConfiguration { Output = output });

        Assert.Equal(0, exitCode);
        Assert.Contains("sync", output.ToString());
        Assert.False(Directory.Exists(mod.PathOf("Generated")));
    }

    [Fact]
    public void ToolErrors_ExitWithOneWithoutAStackTrace()
    {
        var error = new StringWriter();
        var original = Console.Error;
        Console.SetError(error);
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), "no-such-mod-" + Guid.NewGuid().ToString("N"));
            var exitCode = ToolCli.CreateRootCommand().Parse($"matrix --root \"{missing}\"").Invoke();

            Assert.Equal(1, exitCode);
            Assert.StartsWith("error: No versions.json", error.ToString());
            Assert.DoesNotContain(" at ", error.ToString());
        }
        finally
        {
            Console.SetError(original);
        }
    }
}
