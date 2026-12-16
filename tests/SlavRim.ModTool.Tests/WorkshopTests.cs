using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Tests;

public class WorkshopTests
{
    [Fact]
    public void About_ReadsNameDescriptionAndVersions()
    {
        using var mod = new TestMod("1.6", "1.7");
        var about = mod.Write(
            "Assets/About/About.xml",
            """
            <ModMetaData>
              <name> My Mod </name>
              <supportedVersions><li>1.6</li><li>1.7</li></supportedVersions>
              <description><![CDATA[Line one
            [b]Line two[/b]]]></description>
            </ModMetaData>
            """);

        var metadata = AboutMetadata.Load(about);

        Assert.Equal("My Mod", metadata.Name);
        Assert.Equal("Line one\n[b]Line two[/b]", metadata.Description.Replace("\r\n", "\n"));
        Assert.Equal(["Mod", "1.6", "1.7"], PublishCommand.Tags(metadata, mod.Table));
    }

    [Fact]
    public void About_RequiresAName()
    {
        using var mod = new TestMod("1.7");
        var about = mod.Write("Assets/About/About.xml", "<ModMetaData><description>x</description></ModMetaData>");

        Assert.Throws<ToolException>(() => AboutMetadata.Load(about));
    }

    [Fact]
    public void PublishedFileId_RoundTrips()
    {
        using var mod = new TestMod("1.7");
        var about = mod.PathOf("Assets", "About");

        Assert.Null(PublishedFileIdFile.Read(about));
        PublishedFileIdFile.Write(about, 3_141_592_653UL);
        Assert.Equal(3_141_592_653UL, PublishedFileIdFile.Read(about));
    }

    [Fact]
    public void PublishedFileId_RejectsGarbage()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/About/PublishedFileId.txt", "not a number");

        Assert.Throws<ToolException>(() => PublishedFileIdFile.Read(mod.PathOf("Assets", "About")));
    }

    [Fact]
    public void SteamNative_ShipsALibraryForThisPlatform()
    {
        Assert.True(File.Exists(SteamNative.LibraryPath), $"Missing {SteamNative.LibraryPath}");
    }
}
