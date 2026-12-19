using System.Xml.Linq;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Tests;

public class ReadmeDescriptionTests
{
    private const string Sample = """
        # My Mod

        Adds **better** guns and *fancy* hats. Visit [the wiki](https://example.com/wiki)
        or https://example.com directly.

        ## Features

        - Guns
        - Hats with `[b]` tags
          1. Nested
          2. Ordered

        > Quoted ~~old~~ text

        ```
        code [b]here[/b]
        ```

        ---

        | Game | Supported |
        |---|---|
        | 1.6 | yes |

        ![Banner](https://example.com/banner.png)
        """;

    [Fact]
    public void Extract_ReturnsTheMarkedSectionsOrNull()
    {
        Assert.Null(ReadmeDescription.Extract("# Dev notes\n"));

        var readme = $"# Title\n{ReadmeDescription.StartMarker}\nFirst\n{ReadmeDescription.EndMarker}\nBuild notes\r\n{ReadmeDescription.StartMarker}\r\nSecond\r\n{ReadmeDescription.EndMarker}\n";
        Assert.Equal("First\n\nSecond", ReadmeDescription.Extract(readme));

        Assert.Throws<InvalidOperationException>(() => ReadmeDescription.Extract($"{ReadmeDescription.StartMarker}\nopen"));
        Assert.Throws<InvalidOperationException>(() => ReadmeDescription.Extract($"closed\n{ReadmeDescription.EndMarker}"));
    }

    [Fact]
    public void ToSteam_ConvertsMarkdownToBBCode()
    {
        var expected = """
            [h1]My Mod[/h1]
            Adds [b]better[/b] guns and [i]fancy[/i] hats. Visit [url=https://example.com/wiki]the wiki[/url] or https://example.com directly.

            [h2]Features[/h2]
            [list]
            [*]Guns
            [*]Hats with [noparse][b][/noparse] tags
            [olist]
            [*]Nested
            [*]Ordered
            [/olist]
            [/list]

            [quote]Quoted [strike]old[/strike] text[/quote]

            [code][noparse]code [b]here[/b][/noparse][/code]

            [hr][/hr]

            [table]
            [tr][th]Game[/th][th]Supported[/th][/tr]
            [tr][td]1.6[/td][td]yes[/td][/tr]
            [/table]

            [img]https://example.com/banner.png[/img]
            """;

        Assert.Equal(expected.ReplaceLineEndings("\n"), ReadmeDescription.ToSteam(Sample.ReplaceLineEndings("\n"), out var warnings));
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("Write [b] for bold", "[noparse]Write [b] for bold[/noparse]")]
    [InlineData("Escaped \\[url\\] and **[*]**", "[noparse]Escaped [url] and [/noparse][b][noparse][*][/noparse][/b]")]
    [InlineData("Supports [1.6] only", "Supports [1.6] only")]
    public void ToSteam_ShowsTagLikeTextLiterally(string markdown, string expected) =>
        Assert.Equal(expected, ReadmeDescription.ToSteam(markdown));

    [Fact]
    public void ToSteam_WarnsAboutWhatSteamCannotShow()
    {
        var steam = ReadmeDescription.ToSteam(
            "See [the docs](docs/usage.md), [below](#usage) and ![shot](images/shot.png).\n\n<p align=\"center\">x</p>\n\n<!-- comment -->",
            out var warnings);

        Assert.Equal("See the docs, below and .", steam);
        Assert.Equal(3, warnings.Count);
        Assert.Contains(warnings, warning => warning.Contains("docs/usage.md"));
        Assert.Contains(warnings, warning => warning.Contains("images/shot.png"));
        Assert.Contains(warnings, warning => warning.Contains("raw HTML"));
    }

    [Fact]
    public void ToRimWorld_UsesUnityRichText()
    {
        var expected = """
            <b>My Mod</b>
            Adds <b>better</b> guns and <i>fancy</i> hats. Visit the wiki (https://example.com/wiki) or https://example.com directly.

            <b>Features</b>
            • Guns
            • Hats with [b] tags
                1. Nested
                2. Ordered

            <i>Quoted old text</i>

            code [b]here[/b]

            ————————————————

            <b>Game | Supported</b>
            1.6 | yes
            """;

        Assert.Equal(expected.ReplaceLineEndings("\n"), ReadmeDescription.ToRimWorld(Sample.ReplaceLineEndings("\n")));
    }

    [Fact]
    public void Sync_WritesTheReadmeDescriptionToAboutXml()
    {
        using var mod = new TestMod("1.6", "1.7");
        var repo = RepoLayout.Discover(mod.Root);
        var about = mod.Write("Assets/About/About.xml", "<ModMetaData><name>Test</name><description>Old</description></ModMetaData>");
        mod.Write("README.md", $"# Dev\n\n{ReadmeDescription.StartMarker}\nA **great** mod.\n{ReadmeDescription.EndMarker}\n\nBuild it.\n");

        Assert.Equal(1, SyncCommand.Run(repo, check: true));
        Assert.Equal(0, SyncCommand.Run(repo, check: false));
        Assert.Equal(0, SyncCommand.Run(repo, check: true));

        var text = File.ReadAllText(about);
        Assert.Contains("<![CDATA[A <b>great</b> mod.]]>", text);
        Assert.Equal("A <b>great</b> mod.", AboutMetadata.Load(about).Description);

        var steam = PublishCommand.WorkshopDescription(repo, AboutMetadata.Load(about));
        Assert.Equal("A [b]great[/b] mod.", steam);
    }

    [Fact]
    public void Sync_KeepsTheAboutDescriptionWithoutMarkers()
    {
        using var mod = new TestMod("1.7");
        var repo = RepoLayout.Discover(mod.Root);
        var about = mod.Write("Assets/About/About.xml", "<ModMetaData><name>Test</name><description>Hand written</description></ModMetaData>");
        mod.Write("README.md", "# A **README** without markers\n");

        SyncCommand.Run(repo, check: false);

        var metadata = AboutMetadata.Load(about);
        Assert.Equal("Hand written", metadata.Description);
        Assert.Equal("Hand written", PublishCommand.WorkshopDescription(repo, metadata));
    }

    [Fact]
    public void About_DescriptionIsAddedWhenMissing()
    {
        using var mod = new TestMod("1.7");

        var updated = XDocument.Parse(AboutUpdater.Update("<ModMetaData><name>Test</name></ModMetaData>", mod.Table, description: "Plain")).Root!;

        Assert.Equal("Plain", updated.Element("description")!.Value);
    }
}
