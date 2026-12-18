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

        Assert.Equal(0, Run($"update --package-version 1.2.3-ci.4 --no-restore --root \"{mod.Root}\""));

        Assert.Equal("1.2.3-ci.4", SdkPin(mod));
        Assert.Equal("1.2.3-ci.4", ToolPin(mod));
        Assert.Equal("10.0.100", JsonNode.Parse(File.ReadAllText(mod.PathOf("global.json")))!["sdk"]!["version"]!.GetValue<string>());
    }

    [Fact]
    public void PackageVersion_CanDowngrade()
    {
        using var mod = new TestMod("1.7");
        Assert.Equal(0, Run($"update --package-version 2.0.0 --no-restore --root \"{mod.Root}\""));
        Assert.Equal(0, Run($"update --package-version 1.0.0 --no-restore --root \"{mod.Root}\""));

        Assert.Equal("1.0.0", SdkPin(mod));
        Assert.Equal("1.0.0", ToolPin(mod));
    }

    [Fact]
    public void PackageVersion_CheckComparesExactly()
    {
        using var mod = new TestMod("1.7");
        Assert.Equal(0, Run($"update --package-version 1.0.0 --no-restore --root \"{mod.Root}\""));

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

        Assert.Equal(1, Run($"update --package-version \"{version}\" --no-restore --root \"{mod.Root}\""));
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
}
