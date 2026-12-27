using System.Text.Json.Nodes;
using SlavRim.ModTool.Cli;

namespace SlavRim.ModTool.Tests;

/// <summary>update --package-version, which pins without querying NuGet.</summary>
[Collection(EnvironmentCollection.Name)]
public class UpdateTests
{
    private static int Run(string arguments) =>
        ToolCli.CreateRootCommand().Parse(arguments).Invoke();

    private static string SdkPin(TestMod mod) =>
        JsonNode.Parse(File.ReadAllText(mod.PathOf("global.json")))!["msbuild-sdks"]!["SlavRim.ModSdk"]!.GetValue<string>();

    private static string ToolPin(TestMod mod) =>
        JsonNode.Parse(File.ReadAllText(mod.PathOf(".config", "dotnet-tools.json")))!["tools"]!["SlavRim.ModTool"]!["version"]!.GetValue<string>();

    [Fact]
    public void PackageVersion_PinsBothAndKeepsOtherSettings()
    {
        using var mod = new TestMod("1.7");
        mod.Write("global.json", """
            {
              "sdk": { "version": "10.0.100" },
              "msbuild-sdks": { "SlavRim.ModSdk": "0.1.0" }
            }
            """);

        Assert.Equal(0, Run($"update --package-version 1.2.3-ci.4 --no-restore --no-sync --root \"{mod.Root}\""));

        Assert.Equal("1.2.3-ci.4", SdkPin(mod));
        Assert.Equal("1.2.3-ci.4", ToolPin(mod));
        Assert.Equal("10.0.100", JsonNode.Parse(File.ReadAllText(mod.PathOf("global.json")))!["sdk"]!["version"]!.GetValue<string>());
    }

    [Fact]
    public void PackageVersion_CanDowngrade()
    {
        using var mod = new TestMod("1.7");
        Assert.Equal(0, Run($"update --package-version 2.0.0 --no-restore --no-sync --root \"{mod.Root}\""));
        Assert.Equal(0, Run($"update --package-version 1.0.0 --no-restore --no-sync --root \"{mod.Root}\""));

        Assert.Equal("1.0.0", SdkPin(mod));
        Assert.Equal("1.0.0", ToolPin(mod));
    }

    [Fact]
    public void PackageVersion_CheckComparesExactly()
    {
        using var mod = new TestMod("1.7");
        Assert.Equal(0, Run($"update --package-version 1.0.0 --no-restore --no-sync --root \"{mod.Root}\""));

        Assert.Equal(0, Run($"update --check --package-version 1.0.0 --root \"{mod.Root}\""));
        Assert.Equal(1, Run($"update --check --package-version 0.9.0 --root \"{mod.Root}\""));
        Assert.Equal("1.0.0", SdkPin(mod));
    }

    [Theory]
    [InlineData("latest")]
    [InlineData("1")]
    [InlineData("1.0.0;rm")]
    public void PackageVersion_RejectsInvalidVersions(string version)
    {
        using var mod = new TestMod("1.7");

        Assert.Equal(1, Run($"update --package-version \"{version}\" --no-restore --no-sync --root \"{mod.Root}\""));
        Assert.False(File.Exists(mod.PathOf("global.json")));
    }

    [Fact]
    public void ParseToolListVersion_FindsThePackage()
    {
        const string output = """
            Package Id           Version      Commands
            ------------------------------------------------
            dotnet-ef            9.0.0        dotnet-ef
            slavrim.modtool      0.3.3        rim-mod-tool
            """;

        Assert.Equal("0.3.3", Commands.UpdateCommand.ParseToolListVersion(output, "SlavRim.ModTool"));
        Assert.Null(Commands.UpdateCommand.ParseToolListVersion(output, "Other.Tool"));
    }

    [Fact]
    public void IsUnderDirectory_MatchesOnlyTheDirectoryAndItsContents()
    {
        var store = Path.Combine(Path.GetTempPath(), "tools", ".store", "slavrim.modtool");

        Assert.True(Commands.UpdateCommand.IsUnderDirectory(Path.Combine(store, "0.3.4", "tools") + Path.DirectorySeparatorChar, store));
        Assert.True(Commands.UpdateCommand.IsUnderDirectory(store, store + Path.DirectorySeparatorChar));
        Assert.True(Commands.UpdateCommand.IsUnderDirectory(Path.Combine(store.ToUpperInvariant(), "x"), store));
        Assert.False(Commands.UpdateCommand.IsUnderDirectory(store + "-other", store));
        Assert.False(Commands.UpdateCommand.IsUnderDirectory(Path.GetTempPath(), store));
    }

    [Fact]
    public void DeferredUpdateScript_WaitsThenRunsTheQuotedUpdate()
    {
        var script = Commands.UpdateCommand.DeferredUpdateScript(
            1234,
            @"C:\Program Files\it's\dotnet.exe",
            ["tool", "update", "--global", "SlavRim.ModTool", "--version", "0.4.0"]);

        var wait = script.IndexOf("Wait-Process -Id 1234", StringComparison.Ordinal);
        var update = script.IndexOf(@"& 'C:\Program Files\it''s\dotnet.exe' 'tool' 'update' '--global' 'SlavRim.ModTool' '--version' '0.4.0'", StringComparison.Ordinal);
        Assert.True(wait >= 0 && update > wait, script);
        Assert.Contains("$LASTEXITCODE", script);
    }
}
