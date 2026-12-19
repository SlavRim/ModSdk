using System.Text.Json.Nodes;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;

namespace SlavRim.ModTool.Tests;

[Collection(EnvironmentCollection.Name)]
public class SetupTests
{
    private static int Run(string arguments) =>
        ToolCli.CreateRootCommand().Parse(arguments).Invoke();

    private static string SdkPin(TestMod mod) =>
        JsonNode.Parse(File.ReadAllText(mod.PathOf("global.json")))!["msbuild-sdks"]!["SlavRim.ModSdk"]!.GetValue<string>();

    private static string ToolPin(TestMod mod) =>
        JsonNode.Parse(File.ReadAllText(mod.PathOf(".config", "dotnet-tools.json")))!["tools"]!["SlavRim.ModTool"]!["version"]!.GetValue<string>();

    [Fact]
    public void Setup_SwitchesSdkAndPinsThisToolsVersion()
    {
        using var mod = new TestMod("1.7");
        mod.Write("src/TestMod.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><ModName>TestMod</ModName></PropertyGroup></Project>");

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        Assert.StartsWith("<Project Sdk=\"SlavRim.ModSdk\">", File.ReadAllText(mod.PathOf("src", "TestMod.csproj")));
        Assert.Equal(SetupCommand.ToolVersion(), SdkPin(mod));
        Assert.Equal(SetupCommand.ToolVersion(), ToolPin(mod));
        Assert.DoesNotContain('+', SetupCommand.ToolVersion());
    }

    [Fact]
    public void Setup_KeepsExistingPins()
    {
        using var mod = new TestMod("1.7");
        Assert.Equal(0, Run($"update --package-version 9.9.9 --no-restore --root \"{mod.Root}\""));

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        Assert.Equal("9.9.9", SdkPin(mod));
        Assert.Equal("9.9.9", ToolPin(mod));
    }

    [Fact]
    public void Setup_FillsOnlyTheMissingPin()
    {
        using var mod = new TestMod("1.7");
        mod.Write("global.json", """{ "sdk": { "version": "10.0.100" }, "msbuild-sdks": { "SlavRim.ModSdk": "9.9.9" } }""");

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        Assert.Equal("9.9.9", SdkPin(mod));
        Assert.Equal(SetupCommand.ToolVersion(), ToolPin(mod));
    }

    [Fact]
    public void Setup_AddsBuildMetadataWhenSwitchingToTheSdk()
    {
        using var mod = new TestMod("1.7");
        mod.Write("src/My Mod.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><ModName>TestMod</ModName></PropertyGroup></Project>");
        File.Delete(mod.PathOf("src", "TestMod.csproj"));

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        var content = File.ReadAllText(mod.PathOf("src", "BuildMetadata.cs"));
        Assert.StartsWith("namespace My.Mod;", content);
        Assert.Contains("public static string Version => Get(nameof(Version));", content);
    }

    [Fact]
    public void Setup_KeepsAnExistingBuildMetadata()
    {
        using var mod = new TestMod("1.7");
        mod.Write("src/TestMod.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><RootNamespace>Custom</RootNamespace></PropertyGroup></Project>");
        mod.Write("src/Util/BuildMetadata.cs", "// mine");

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        Assert.Equal("// mine", File.ReadAllText(mod.PathOf("src", "Util", "BuildMetadata.cs")));
        Assert.False(File.Exists(mod.PathOf("src", "BuildMetadata.cs")));
    }

    [Fact]
    public void Setup_DoesNotAddBuildMetadataToAProjectAlreadyOnTheSdk()
    {
        using var mod = new TestMod("1.7");

        Assert.Equal(0, Run($"setup --no-restore --root \"{mod.Root}\""));

        Assert.False(File.Exists(mod.PathOf("src", "BuildMetadata.cs")));
    }

    [Fact]
    public void BuildMetadataTemplate_MatchesExampleMod()
    {
        // ExampleMod is a submodule: skip when it is not checked out.
        var example = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ExampleMod", "src", "BuildMetadata.cs");
        if (!File.Exists(example))
        {
            return;
        }

        static string Normalize(string text) => text.Replace("\r\n", "\n").TrimEnd();
        Assert.Equal(Normalize(File.ReadAllText(example)), Normalize(BuildMetadataWriter.Render("ExampleMod")));
    }
}
