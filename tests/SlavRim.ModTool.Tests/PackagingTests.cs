using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Packaging;

namespace SlavRim.ModTool.Tests;

public class PackagingTests
{
    [Fact]
    public void Stage_CopiesAssetsWithoutLegacyAssembliesAndOnlyListedVersions()
    {
        using var mod = new TestMod("1.6", "1.7");
        mod.Write("Assets/About/About.xml", "<ModMetaData />");
        mod.Write("Assets/1.7/Assemblies/Legacy.dll");
        mod.Write("Assets/Assemblies/Legacy.dll");
        mod.Write("build/TestMod/1.6/Assemblies/TestMod.dll");
        mod.Write("build/TestMod/1.7/Assemblies/TestMod.dll");
        mod.Write("build/TestMod/1.5/Assemblies/TestMod.dll"); // Removed from versions.json.

        var properties = RepoLayout.Discover(mod.Root).StaticProperties();
        var stage = mod.PathOf("stage");
        var result = ModStager.Stage(properties, mod.Table, properties.ModOutputDir, stage, _ => false);

        Assert.Equal(["1.6", "1.7"], result.Included);
        Assert.True(File.Exists(Path.Combine(stage, "About", "About.xml")));
        Assert.True(File.Exists(Path.Combine(stage, "1.7", "Assemblies", "TestMod.dll")));
        Assert.False(File.Exists(Path.Combine(stage, "1.7", "Assemblies", "Legacy.dll")));
        Assert.False(Directory.Exists(Path.Combine(stage, "Assemblies")));
        Assert.False(Directory.Exists(Path.Combine(stage, "1.5")));
    }

    [Fact]
    public void Stage_FailsWhenARequiredVersionWasNotBuilt()
    {
        using var mod = new TestMod("1.6", "1.7");
        mod.Write("build/TestMod/1.7/Assemblies/TestMod.dll");

        var properties = RepoLayout.Discover(mod.Root).StaticProperties();
        var exception = Assert.Throws<ToolException>(() =>
            ModStager.Stage(properties, mod.Table, properties.ModOutputDir, mod.PathOf("stage"), _ => false));

        Assert.Contains("1.6", exception.Message);
    }

    [Fact]
    public void Stage_ToleratesAllowedMissingVersions()
    {
        using var mod = new TestMod("1.6", "1.7");
        mod.Write("artifacts/1.7/Assemblies/TestMod.dll");

        var properties = RepoLayout.Discover(mod.Root).StaticProperties();
        var result = ModStager.Stage(properties, mod.Table, mod.PathOf("artifacts"), mod.PathOf("stage"), version => version.Version == "1.6");

        Assert.Equal(["1.7"], result.Included);
        Assert.Equal(["1.6"], result.Missing);
        Assert.True(File.Exists(mod.PathOf("stage", "1.7", "Assemblies", "TestMod.dll")));
    }

    [Fact]
    public void Stage_RefusesDebugBuilds()
    {
        using var mod = new TestMod("1.7");
        mod.Write("build/TestMod/1.7/Assemblies/TestMod.dll");
        mod.Write("build/TestMod/1.7/build-info.json", """{ "gameVersion": "1.7", "configuration": "1.7_DEBUG" }""");

        var properties = RepoLayout.Discover(mod.Root).StaticProperties();
        var exception = Assert.Throws<ToolException>(() =>
            ModStager.Stage(properties, mod.Table, properties.ModOutputDir, mod.PathOf("stage"), _ => false));

        Assert.Contains("1.7_DEBUG", exception.Message);
    }

    [Fact]
    public void Stage_ReportsEachVersionsModVersion()
    {
        using var mod = new TestMod("1.6", "1.7");
        mod.Write("build/TestMod/1.6/Assemblies/TestMod.dll");
        mod.Write("build/TestMod/1.6/build-info.json", """{ "version": "1.2.0", "gameVersion": "1.6", "configuration": "1.6" }""");
        mod.Write("build/TestMod/1.7/Assemblies/TestMod.dll");
        mod.Write("build/TestMod/1.7/build-info.json", """{ "gameVersion": "1.7", "configuration": "1.7" }""");

        var properties = RepoLayout.Discover(mod.Root).StaticProperties();
        var result = ModStager.Stage(properties, mod.Table, properties.ModOutputDir, mod.PathOf("stage"), _ => false);

        Assert.Equal("1.2.0", result.ModVersions["1.6"]);
        Assert.Null(result.ModVersions["1.7"]);
    }
}
