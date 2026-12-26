using System.Xml.Linq;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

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
    public void VersionSelection_UsesTheStatedHarmonyOrTheLowestStatedOne()
    {
        using var mod = new TestMod("1.3", "1.5", "1.7", "1.8");
        mod.Table.Get("1.5").Harmony = "2.3.*";
        mod.Table.Get("1.7").Harmony = "3.*-*";
        mod.Table.Get("1.3").Harmony = null;

        var document = XDocument.Parse(VersionSelectionGenerator.Generate(mod.Table));
        string Harmony(string version) => document
            .Descendants("When")
            .Single(when => when.Attribute("Condition")!.Value.Contains($"'{version}'"))
            .Descendants("RimWorldHarmonyVersion")
            .Single()
            .Value;

        Assert.Equal("2.3.*", Harmony("1.5"));
        Assert.Equal("3.*-*", Harmony("1.7"));
        // 1.3 and 1.8 state none: the lowest stated version (1.5's) applies.
        Assert.Equal("2.3.*", Harmony("1.3"));
        Assert.Equal("2.3.*", Harmony("1.8"));
    }

    [Fact]
    public void VersionSelection_FallsBackWhenNoVersionStatesHarmony()
    {
        using var mod = new TestMod("1.6");
        Assert.Equal(VersionTable.FallbackHarmonyVersion, mod.Table.HarmonyVersionFor(mod.Table.Get("1.6")));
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
    public void LoadFolders_KeepsCustomEntriesOfListedVersions()
    {
        using var mod = new TestMod("1.6", "1.7");
        const string current = """
            <loadFolders>
            	<v1.5><li>/</li><li>1.5</li></v1.5>
            	<v1.6>
            		<li>/</li>
            		<li>1.6</li>
            		<!-- DLC -->
            		<li IfModActive="Ludeon.Rimworld.Odyssey">1.6/Odyssey</li>
            		<li IfModActive="vanillaquestsexpanded.dronefactory">1.6/DroneFactory</li>
            	</v1.6>
            	<v1.7><li IfModActive="Some.Mod">1.7/Compat</li></v1.7>
            </loadFolders>
            """;

        var generated = LoadFoldersGenerator.Generate(mod.Table, current);
        var root = XDocument.Parse(generated).Root!;
        string[] Entries(string version) => root.Element(version)!.Elements("li")
            .Select(li => li.Attribute("IfModActive") is { } condition ? $"{li.Value}?{condition.Value}" : li.Value)
            .ToArray();

        Assert.Null(root.Element("v1.5"));
        Assert.Equal(
            ["/", "1.6", "1.6/Odyssey?Ludeon.Rimworld.Odyssey", "1.6/DroneFactory?vanillaquestsexpanded.dronefactory"],
            Entries("v1.6"));
        Assert.Contains("<!-- DLC -->", generated);
        Assert.Equal(["/", "1.7", "1.7/Compat?Some.Mod"], Entries("v1.7"));

        // Merging again changes nothing, so sync --check passes.
        Assert.Equal(generated, LoadFoldersGenerator.Generate(mod.Table, generated));
    }

    [Fact]
    public void Sync_CheckAcceptsAFileWrittenWithAnEarlierHeader()
    {
        using var mod = new TestMod("1.6");
        var repo = Infrastructure.RepoLayout.Discover(mod.Root);
        Assert.Equal(0, SyncCommand.Run(repo, check: false));

        // As written by rim-mod-tool 0.4.1.
        const string old = """
            <?xml version="1.0" encoding="utf-8"?>
            <!--Generated by rim-mod-tool sync from versions.json. Do not edit.-->
            <loadFolders>
            	<v1.6>
            		<li>/</li>
            		<li>1.6</li>
            	</v1.6>
            </loadFolders>

            """;
        mod.Write("Assets/LoadFolders.xml", old);

        Assert.Equal(0, SyncCommand.Run(repo, check: true));

        Assert.Equal(0, SyncCommand.Run(repo, check: false, force: true));
        Assert.Contains("other entries you add", File.ReadAllText(mod.PathOf("Assets", "LoadFolders.xml")));
    }

    [Fact]
    public void LoadFolders_AddsDeclaredEntriesOnce()
    {
        using var mod = new TestMod("1.6");
        mod.Table.Versions[0].LoadFolders =
        [
            new LoadFolderEntry { Path = "1.6/Odyssey", IfModActive = "Ludeon.Rimworld.Odyssey" },
            new LoadFolderEntry { Path = "1.6/NoOdyssey", IfModNotActive = "Ludeon.Rimworld.Odyssey" },
        ];
        const string current = """<loadFolders><v1.6><li>/</li><li>1.6</li><li IfModActive="ludeon.rimworld.odyssey">1.6/Odyssey</li></v1.6></loadFolders>""";

        var root = XDocument.Parse(LoadFoldersGenerator.Generate(mod.Table, current)).Root!;
        var entries = root.Element("v1.6")!.Elements("li").ToList();

        Assert.Equal(["/", "1.6", "1.6/Odyssey", "1.6/NoOdyssey"], entries.Select(li => li.Value));
        Assert.Equal("Ludeon.Rimworld.Odyssey", entries[3].Attribute("IfModNotActive")!.Value);
    }

    [Fact]
    public void LoadFolders_DeclaredEntriesRoundTripThroughVersionsJson()
    {
        using var mod = new TestMod("1.6");
        var path = mod.PathOf("versions.json");
        mod.Table.Versions[0].LoadFolders = [new LoadFolderEntry { Path = "1.6/Odyssey", IfModActive = "Ludeon.Rimworld.Odyssey" }];
        VersionTableStore.Save(path, mod.Table);

        var json = File.ReadAllText(path);
        Assert.Contains("\"ifModActive\": \"Ludeon.Rimworld.Odyssey\"", json);
        Assert.DoesNotContain("ifModNotActive", json);
        Assert.Equal("1.6/Odyssey", VersionTableStore.Load(path).Versions[0].LoadFolders![0].Path);
    }

    [Fact]
    public void LoadFolders_InvalidExistingFileIsNotOverwritten()
    {
        using var mod = new TestMod("1.6");
        Assert.Throws<InvalidOperationException>(() => LoadFoldersGenerator.Generate(mod.Table, "<loadFolders><v1.6>"));
    }

    [Fact]
    public void Sync_ForceRegeneratesLoadFoldersFromVersionsJsonOnly()
    {
        using var mod = new TestMod("1.6");
        var repo = Infrastructure.RepoLayout.Discover(mod.Root);
        var loadFolders = mod.PathOf("Assets", "LoadFolders.xml");

        mod.Write("Assets/LoadFolders.xml", "<loadFolders><v1.6>");
        Assert.Throws<InvalidOperationException>(() => SyncCommand.Run(repo, check: false));
        Assert.Equal("<loadFolders><v1.6>", File.ReadAllText(loadFolders));

        mod.Write("Assets/LoadFolders.xml", """<loadFolders><v1.6><li IfModActive="Some.Mod">1.6/Compat</li></v1.6></loadFolders>""");
        Assert.Equal(0, SyncCommand.Run(repo, check: false));
        Assert.Contains("1.6/Compat", File.ReadAllText(loadFolders));

        Assert.Equal(0, SyncCommand.Run(repo, check: false, force: true));
        Assert.DoesNotContain("1.6/Compat", File.ReadAllText(loadFolders));

        mod.Write("Assets/LoadFolders.xml", "<loadFolders><v1.6>");
        Assert.Equal(0, SyncCommand.Run(repo, check: false, force: true));
        Assert.Equal(["/", "1.6"], XDocument.Load(loadFolders).Root!.Element("v1.6")!.Elements("li").Select(li => li.Value));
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

    [Fact]
    public void About_UrlIsSetOrInsertedAfterPackageId()
    {
        using var mod = new TestMod("1.7");

        var inserted = XDocument.Parse(AboutUpdater.Update("<ModMetaData><name>Test</name><author>Me</author><packageId>Me.Test</packageId></ModMetaData>", mod.Table, url: "https://github.com/Me/Test")).Root!;
        Assert.Equal(["name", "author", "packageId", "url", "supportedVersions"], inserted.Elements().Select(element => element.Name.LocalName));
        Assert.Equal("https://github.com/Me/Test", inserted.Element("url")!.Value);

        const string about = "<ModMetaData><name>Test</name><url>https://old.example</url></ModMetaData>";
        Assert.Equal("https://github.com/Me/Test", XDocument.Parse(AboutUpdater.Update(about, mod.Table, url: "https://github.com/Me/Test")).Root!.Element("url")!.Value);
        Assert.Equal("https://old.example", XDocument.Parse(AboutUpdater.Update(about, mod.Table)).Root!.Element("url")!.Value);
    }

    [Theory]
    [InlineData("https://github.com/Me/Test", "https://github.com/Me/Test")]
    [InlineData("https://github.com/Me/Test.git", "https://github.com/Me/Test")]
    [InlineData("https://user:token@github.com/Me/Test.git/", "https://github.com/Me/Test")]
    [InlineData("git@github.com:Me/Test.git", "https://github.com/Me/Test")]
    [InlineData("ssh://git@github.com:22/Me/Test.git", "https://github.com/Me/Test")]
    [InlineData("http://git.local:8080/Me/Test", "http://git.local:8080/Me/Test")]
    [InlineData("/home/me/repos/Test", null)]
    [InlineData("C:/repos/Test", null)]
    [InlineData("file:///repos/Test", null)]
    public void GitRemote_BecomesAWebUrl(string remote, string? expected) =>
        Assert.Equal(expected, GitRemote.ToWebUrl(remote));

    [Fact]
    public void GitRemote_UsesTheBranchUpstreamOrOrigin()
    {
        using var mod = new TestMod("1.7");
        Assert.Null(GitRemote.UpstreamUrl(mod.Root));

        void Git(params string[] arguments) => Assert.Equal(0, ProcessRunner.Capture("git", arguments, mod.Root).ExitCode);
        Git("init", "--quiet", "--initial-branch=main");
        Git("remote", "add", "origin", "git@github.com:Me/Origin.git");
        Git("remote", "add", "fork", "https://github.com/Me/Fork.git");
        Assert.Equal("https://github.com/Me/Origin", GitRemote.UpstreamUrl(mod.Root));

        Git("config", "branch.main.remote", "fork");
        Assert.Equal("https://github.com/Me/Fork", GitRemote.UpstreamUrl(mod.Root));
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
