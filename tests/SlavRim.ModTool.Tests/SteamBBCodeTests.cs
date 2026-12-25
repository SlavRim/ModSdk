using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

public class SteamBBCodeTests
{
    [Fact]
    public void ToMarkdown_ConvertsTheCommonTags()
    {
        var bbcode = """
            [h1]My Mod[/h1]
            Adds [b]better[/b] guns and [i]fancy[/i] hats. See [url=https://example.com/wiki]the wiki[/url] or [url]https://example.com[/url].

            [h2]Features[/h2]
            [list]
            [*]Guns
            [*]Hats
            [olist]
            [*]Top hat
            [*]Cowboy hat
            [/olist]
            [/list]

            [quote]Requires [strike]Harmony 1.x[/strike] Harmony 2.[/quote]

            [hr][/hr]

            [img]https://example.com/banner.png[/img]
            """;

        Assert.Equal(
            """
            # My Mod

            Adds **better** guns and *fancy* hats. See [the wiki](https://example.com/wiki) or <https://example.com>.

            ## Features

            - Guns
            - Hats
              1. Top hat
              2. Cowboy hat

            > Requires ~~Harmony 1.x~~ Harmony 2.

            ---

            ![](https://example.com/banner.png)
            """.ReplaceLineEndings("\n"),
            SteamBBCode.ToMarkdown(bbcode));
    }

    [Fact]
    public void ToMarkdown_KeepsLineBreaksAndEscapesMarkdown()
    {
        var markdown = SteamBBCode.ToMarkdown("First line\nSecond * line _x_ and snake_case\n\n# not a heading\n1. not a list\nhttps://example.com/a_b_c");

        Assert.Equal(
            "First line\\\nSecond \\* line \\_x\\_ and snake_case\n\n\\# not a heading\\\n1\\. not a list\\\nhttps://example.com/a_b_c",
            markdown);
    }

    [Fact]
    public void ToMarkdown_ConvertsTablesAndCode()
    {
        var markdown = SteamBBCode.ToMarkdown("[table][tr][th]Game[/th][th]Supported[/th][/tr][tr][td]1.6[/td][td]a|b[/td][/tr][/table]\n[code]x [noparse][b]y[/b][/noparse] ```[/code]");

        Assert.Equal("| Game | Supported |\n|---|---|\n| 1.6 | a\\|b |\n\n````\nx [b]y[/b] ```\n````", markdown);
    }

    [Fact]
    public void ToMarkdown_KeepsNoparseTextLiteral()
    {
        Assert.Equal("Use `[b]` for bold", SteamBBCode.ToMarkdown("Use [noparse][b][/noparse] for bold"));
    }

    [Fact]
    public void ToMarkdown_MovesSpacesOutsideEmphasis()
    {
        Assert.Equal("a **b** c", SteamBBCode.ToMarkdown("a [b]b [/b]c"));
        Assert.Equal("ab", SteamBBCode.ToMarkdown("a[b][/b]b"));
    }

    [Fact]
    public void ToMarkdown_ReportsWhatMarkdownCannotCarry()
    {
        var markdown = SteamBBCode.ToMarkdown(
            "[url=steam://x]app[/url] [img]{STEAM_CLAN_IMAGE}/a.png[/img] [previewyoutube=abc;full][/previewyoutube]",
            out var warnings);

        Assert.Contains("[YouTube video](https://www.youtube.com/watch?v=abc)", markdown);
        Assert.Equal(3, warnings.Count);
    }

    [Fact]
    public void ToMarkdown_AssumesHttpsForLinksWithoutProtocol()
    {
        var markdown = SteamBBCode.ToMarkdown(
            "[url=steamcommunity.com/workshop/filedetails/?id=1]mod[/url] [img]example.com/a.png[/img]",
            out var warnings);

        Assert.Equal("[mod](https://steamcommunity.com/workshop/filedetails/?id=1) ![](https://example.com/a.png)", markdown);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("[img]https://example.com/a%20b.png[/img]")]
    [InlineData("[img=https://example.com/a%20b.png][/img]")]
    [InlineData("[img=https://example.com/a%20b.png]")]
    [InlineData("[IMG=https://example.com/a%20b.png][/IMG]")]
    public void ToMarkdown_ReadsEveryFormOfImage(string bbcode)
    {
        Assert.Equal("![](https://example.com/a%20b.png)", SteamBBCode.ToMarkdown(bbcode));
        Assert.Equal(
            "![](https://example.com/a.png)\\\nafter\\\n![](https://example.com/b.png)",
            SteamBBCode.ToMarkdown("[img=https://example.com/a.png]\nafter\n[img=https://example.com/b.png]"));
    }

    [Fact]
    public void ToMarkdown_KeepsIndentingNoBreakSpaces()
    {
        Assert.Equal("&nbsp;&nbsp;*Worry*", SteamBBCode.ToMarkdown("\u00a0\u00a0[i]Worry[/i]"));
    }

    [Fact]
    public void ToMarkdown_EncodesUnderlineAndSpoilerAsHtml()
    {
        var markdown = SteamBBCode.ToMarkdown("Some [u]underlined [b]bold[/b][/u] text\n[spoiler]Hidden [i]text[/i][/spoiler]\nAfter", out var warnings);

        Assert.Equal(
            "Some <u>underlined **bold**</u> text\n\n<details>\n<summary>Spoiler</summary>\n\nHidden *text*\n\n</details>\n\nAfter",
            markdown.Replace("\\\n", "\n"));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Html_UnderlineAndSpoilerBecomeBBCodeAgain()
    {
        const string Markdown = "Some <u>under</u> text and <ins>more</ins>\n\n<details>\n<summary>Spoiler</summary>\n\nHidden **bold**\n\n- one\n- two\n\n</details>\n\nAfter";
        var steam = ReadmeDescription.ToSteam(Markdown, out var warnings);

        Assert.Equal("Some [u]under[/u] text and [u]more[/u]\n\n[spoiler]Hidden [b]bold[/b]\n\n[list]\n[*]one\n[*]two\n[/list][/spoiler]\n\nAfter", steam);
        Assert.Empty(warnings);

        // Everything on consecutive lines is one HTML block; its content is still Markdown.
        Assert.Equal("[spoiler]a [b]b[/b][/spoiler]", ReadmeDescription.ToSteam("<details><summary>Spoiler</summary>a **b**</details>"));

        // In the mod list the text is plain.
        Assert.Equal("Some under text\n\nHidden bold", ReadmeDescription.ToRimWorld("Some <u>under</u> text\n\n<details>\n<summary>S</summary>\n\nHidden **bold**\n\n</details>").Replace("<b>", "").Replace("</b>", ""));
    }

    [Fact]
    public void RoundTrip_KeepsUnderlineAndSpoiler()
    {
        const string Steam = "[u]under[/u]\n\n[spoiler]hidden[/spoiler]";
        Assert.Equal(Steam, ReadmeDescription.ToSteam(SteamBBCode.ToMarkdown(Steam)));
    }

    [Fact]
    public void Canonical_IgnoresSpellingAndSpacingThatDoNotChangeThePage()
    {
        Assert.Equal(
            SteamBBCode.Canonical("[h1]A[/h1]\r\n\r\n[img=https://x/a.png][/img]\r\n[list]\r\n[*] one \r\n\r\n[*] two\r\n[/list]\r\n\r\nend"),
            SteamBBCode.Canonical("[h1]A[/h1]\n[img]https://x/a.png[/img]\n[list]\n[*]one\n[*]two\n[/list]\nend"));
        Assert.NotEqual(SteamBBCode.Canonical("a\nb"), SteamBBCode.Canonical("a b"));
    }

    [Fact]
    public void ToMarkdown_TreatsUnknownAndUnbalancedTagsAsText()
    {
        Assert.Equal("\\[1.6\\] \\[/b\\] \\[\\*\\]", SteamBBCode.ToMarkdown("[1.6] [/b] [*]"));
        Assert.Equal("**open**", SteamBBCode.ToMarkdown("[b]open"));
    }

    [Fact]
    public void RoundTrip_FromMarkdownGivesTheSameBBCode()
    {
        const string Markdown = """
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

            [![Badge](https://example.com/b.svg)](https://example.com)
            """;

        var steam = ReadmeDescription.ToSteam(Markdown);
        var back = SteamBBCode.ToMarkdown(steam);

        Assert.Equal(steam, ReadmeDescription.ToSteam(back));
    }

    [Fact]
    public void Replace_PutsTheDescriptionInTheMarkers()
    {
        var readme = $"# Title\n\nIntro\n\n{ReadmeDescription.StartMarker}\nold\n{ReadmeDescription.EndMarker}\n\n## Building\n";
        Assert.Equal(
            $"# Title\n\nIntro\n\n{ReadmeDescription.StartMarker}\nnew\n{ReadmeDescription.EndMarker}\n\n## Building\n",
            ReadmeDescription.Replace(readme, "new"));
    }

    [Fact]
    public void Replace_KeepsOnlyTheFirstOfSeveralSections()
    {
        var readme = $"{ReadmeDescription.StartMarker}\na\n{ReadmeDescription.EndMarker}\n\nMiddle\n\n{ReadmeDescription.StartMarker}\nb\n{ReadmeDescription.EndMarker}\n";
        var updated = ReadmeDescription.Replace(readme, "new");

        Assert.Equal("new", ReadmeDescription.Extract(updated));
        Assert.Contains("Middle", updated);
    }

    [Fact]
    public void Replace_AddsMarkersUnderTheTitleOrAtTheTop()
    {
        Assert.Equal(
            $"# Title\n\n{ReadmeDescription.StartMarker}\nnew\n{ReadmeDescription.EndMarker}\n\n## Building\n",
            ReadmeDescription.Replace("# Title\n\n## Building\n", "new"));
        Assert.Equal(
            $"{ReadmeDescription.StartMarker}\nnew\n{ReadmeDescription.EndMarker}\n\nNo title\n",
            ReadmeDescription.Replace("No title\n", "new"));
        Assert.Throws<InvalidOperationException>(() => ReadmeDescription.Replace($"{ReadmeDescription.StartMarker}\nopen", "new"));
    }

    [Fact]
    public void PullDescription_WritesTheReadmeFromBBCode()
    {
        using var mod = new TestMod("1.6");
        var repo = RepoLayout.Discover(mod.Root);
        File.WriteAllText(repo.ReadmeFile, "# Mod\n");

        Assert.Equal(0, PullDescriptionCommand.Run(repo, () => "[h2]Hi[/h2]\n[b]there[/b]", print: false));
        Assert.Equal("## Hi\n\n**there**", ReadmeDescription.Extract(File.ReadAllText(repo.ReadmeFile)));

        Assert.Equal(0, PullDescriptionCommand.Run(repo, () => "[h2]Hi[/h2]\n[b]there[/b]", print: false));
        Assert.Throws<SlavRim.ModTool.Cli.ToolException>(() => PullDescriptionCommand.Run(repo, () => "  ", print: false));
    }
}
