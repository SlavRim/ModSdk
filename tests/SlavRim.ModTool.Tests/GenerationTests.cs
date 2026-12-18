using System.Xml.Linq;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;

namespace SlavRim.ModTool.Tests;

public class GenerationTests
{
    [Fact]
    public void VersionSelection_DefinesOrGreaterSymbolsUpToEachVersion()
    {
        using var mod = new TestMod("1.5", "1.7", "1.8", "1.10");

        var document = XDocument.Parse(VersionSelectionGenerator.Generate(mod.Table));
        string Defines(string version) => document
            .Descendants("When")
            .Single(when => when.Attribute("Condition")!.Value.Contains($"'{version}'"))
            .Descendants("RimWorldVersionDefines")
            .Single()
            .Value;

        // Baseline symbols (1.3+) are kept for versions no longer listed; 1.10 sorts after 1.8.
        Assert.Equal("RW_1_3_OR_GREATER;RW_1_4_OR_GREATER;RW_1_5_OR_GREATER", Defines("1.5"));
        Assert.Equal(
            "RW_1_3_OR_GREATER;RW_1_4_OR_GREATER;RW_1_5_OR_GREATER;RW_1_6_OR_GREATER;RW_1_7_OR_GREATER;RW_1_8_OR_GREATER",
            Defines("1.8"));
        Assert.EndsWith("RW_1_8_OR_GREATER;RW_1_10_OR_GREATER", Defines("1.10"));
    }

    [Fact]
    public void Sync_CheckReportsStaleFilesWithoutWriting()
    {
        using var mod = new TestMod("1.6", "1.7");
        var repo = Infrastructure.RepoLayout.Discover(mod.Root);

        Assert.Equal(1, SyncCommand.Run(repo, check: true));
        Assert.False(File.Exists(repo.VersionSelectionFile));

        Assert.Equal(0, SyncCommand.Run(repo, check: false));
        Assert.Equal(0, SyncCommand.Run(repo, check: true));
        Assert.Contains("<v1.7>", File.ReadAllText(mod.PathOf("Assets", "LoadFolders.xml")));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void Sync_KeepsTheLineEndingsOfExistingFiles(string newLine)
    {
        using var mod = new TestMod("1.6", "1.7");
        var repo = Infrastructure.RepoLayout.Discover(mod.Root);
        var loadFolders = mod.PathOf("Assets", "LoadFolders.xml");
        mod.Write("Assets/LoadFolders.xml", string.Join(newLine, "<?xml version=\"1.0\"?>", "<loadFolders />", ""));

        SyncCommand.Run(repo, check: false);

        var text = File.ReadAllText(loadFolders);
        Assert.Contains("<v1.7>", text);
        Assert.Equal(newLine == "\r\n", text.Contains("\r\n"));
    }

    [Fact]
    public void About_PackageIdComesFromTheProject()
    {
        using var mod = new TestMod("1.7");
        const string about = "<ModMetaData><name>Test</name><author>Me</author><packageId>Old.Id</packageId><description>d</description></ModMetaData>";

        var updated = XDocument.Parse(AboutUpdater.Update(about, mod.Table, "Me.TestMod")).Root!;
        Assert.Equal("Me.TestMod", updated.Element("packageId")!.Value);

        var inserted = XDocument.Parse(AboutUpdater.Update("<ModMetaData><name>Test</name><author>Me</author></ModMetaData>", mod.Table, "Me.TestMod")).Root!;
        Assert.Equal(["name", "author", "packageId", "supportedVersions"], inserted.Elements().Select(element => element.Name.LocalName));

        var unchanged = XDocument.Parse(AboutUpdater.Update(about, mod.Table)).Root!;
        Assert.Equal("Old.Id", unchanged.Element("packageId")!.Value);
    }

    [Theory]
    [InlineData("Author.Mod", true)]
    [InlineData("a.b.c1", true)]
    [InlineData("NoPeriod", false)]
    [InlineData("Author..Mod", false)]
    [InlineData(".Author.Mod", false)]
    [InlineData("Author.Mod.", false)]
    [InlineData("Author.My Mod", false)]
    [InlineData("Author.My_Mod", false)]
    public void PackageId_FollowsRimWorldsFormat(string packageId, bool valid) =>
        Assert.Equal(valid, AboutUpdater.IsValidPackageId(packageId));

    [Theory]
    [InlineData("<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>", "<Project Sdk=\"SlavRim.ModSdk\">\n</Project>")]
    [InlineData("<?xml version=\"1.0\"?>\n<Project ToolsVersion=\"15.0\" Sdk='Microsoft.NET.Sdk/9.0.100'>", "<?xml version=\"1.0\"?>\n<Project ToolsVersion=\"15.0\" Sdk='SlavRim.ModSdk'>")]
    [InlineData("<Project Sdk=\"Microsoft.NET.Sdk; Other.Sdk\">", "<Project Sdk=\"SlavRim.ModSdk; Other.Sdk\">")]
    public void ProjectSdk_ReplacesDotnetSdk(string before, string after)
    {
        var (result, content) = ProjectSdkUpdater.Rewrite(before);

        Assert.Equal(ProjectSdkUpdater.Result.Updated, result);
        Assert.Equal(after, content);
    }

    [Theory]
    [InlineData("<Project Sdk=\"SlavRim.ModSdk\">", ProjectSdkUpdater.Result.AlreadyModSdk)]
    [InlineData("<Project Sdk=\"SlavRim.ModSdk/0.3.2\">", ProjectSdkUpdater.Result.AlreadyModSdk)]
    [InlineData("<Project Sdk=\"Microsoft.NET.Sdk.WindowsDesktop\">", ProjectSdkUpdater.Result.Unsupported)]
    [InlineData("<Project>\n  <Import Project=\"Sdk.props\" Sdk=\"Microsoft.NET.Sdk\" />", ProjectSdkUpdater.Result.Unsupported)]
    public void ProjectSdk_LeavesOtherProjectsAlone(string before, ProjectSdkUpdater.Result expected)
    {
        var (result, content) = ProjectSdkUpdater.Rewrite(before);

        Assert.Equal(expected, result);
        Assert.Equal(before, content);
    }

    [Fact]
    public void ProjectSdk_KeepsByteOrderMarkAndFormatting()
    {
        using var mod = new TestMod("1.6");
        var original = "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n\t<PropertyGroup />\r\n</Project>\r\n";
        File.WriteAllText(mod.PathOf("src", "TestMod.csproj"), original, new System.Text.UTF8Encoding(true));

        Assert.Equal(ProjectSdkUpdater.Result.Updated, ProjectSdkUpdater.Update(mod.PathOf("src", "TestMod.csproj")));

        var bytes = File.ReadAllBytes(mod.PathOf("src", "TestMod.csproj"));
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal(original.Replace("Microsoft.NET.Sdk", "SlavRim.ModSdk"), System.Text.Encoding.UTF8.GetString(bytes[3..]));
    }
}
