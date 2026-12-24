using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// The mod description kept in README.md between <c>&lt;!-- DESCRIPTION:START --&gt;</c> and
/// <c>&lt;!-- DESCRIPTION:END --&gt;</c>, converted from Markdown to Steam Workshop BBCode for the
/// Workshop page and to Unity rich text for About.xml (the in-game mod list).
/// </summary>
public static partial class ReadmeDescription
{
    public const string StartMarker = "<!-- DESCRIPTION:START -->";
    public const string EndMarker = "<!-- DESCRIPTION:END -->";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .Build();

    /// <summary>
    /// The Markdown between the DESCRIPTION markers, or null when the README has none (the mod then
    /// keeps the description written in About.xml). Several marked sections are joined in order.
    /// </summary>
    public static string? Extract(string readme)
    {
        var text = XmlIo.Normalize(readme);
        var sections = new List<string>();
        var position = 0;
        while (true)
        {
            var start = text.IndexOf(StartMarker, position, StringComparison.Ordinal);
            if (start < 0)
            {
                break;
            }

            start += StartMarker.Length;
            var end = text.IndexOf(EndMarker, start, StringComparison.Ordinal);
            if (end < 0)
            {
                throw new InvalidOperationException($"README.md has {StartMarker} without a matching {EndMarker}.");
            }

            sections.Add(text[start..end].Trim('\n'));
            position = end + EndMarker.Length;
        }

        if (sections.Count == 0)
        {
            return text.Contains(EndMarker, StringComparison.Ordinal)
                ? throw new InvalidOperationException($"README.md has {EndMarker} without a matching {StartMarker}.")
                : null;
        }

        return string.Join("\n\n", sections);
    }

    /// <summary>
    /// <paramref name="readme"/> with <paramref name="markdown"/> as its description: it replaces the first marked
    /// section (any further ones are removed), or, when the README has none, is added in markers under the title.
    /// </summary>
    public static string Replace(string readme, string markdown)
    {
        var text = XmlIo.Normalize(readme);
        _ = Extract(text); // Throws when the markers do not pair up.
        var block = $"{StartMarker}\n{markdown.Trim('\n')}\n{EndMarker}";

        var start = text.IndexOf(StartMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            var title = Title().Match(text);
            var result = title.Success
                ? $"{text[..(title.Index + title.Length)]}\n\n{block}\n\n{text[(title.Index + title.Length)..].TrimStart('\n')}"
                : $"{block}\n\n{text}";
            return result.TrimEnd('\n') + "\n";
        }

        var builder = new StringBuilder();
        var position = 0;
        var first = true;
        while (start >= 0)
        {
            var end = text.IndexOf(EndMarker, start, StringComparison.Ordinal) + EndMarker.Length;
            builder.Append(text, position, start - position);
            if (first)
            {
                builder.Append(block);
            }

            first = false;
            position = end;
            start = text.IndexOf(StartMarker, position, StringComparison.Ordinal);
        }

        builder.Append(text, position, text.Length - position);
        return ExtraBlankLines().Replace(builder.ToString(), "\n\n");
    }

    /// <summary>Steam Workshop BBCode. Warnings list what could not be carried over (relative links, raw HTML).</summary>
    public static string ToSteam(string markdown, out IReadOnlyList<string> warnings)
    {
        var renderer = new SteamRenderer();
        var result = renderer.Render(markdown);
        warnings = renderer.Warnings.Distinct(StringComparer.Ordinal).ToArray();
        return result;
    }

    public static string ToSteam(string markdown) => ToSteam(markdown, out _);

    /// <summary>Unity rich text as RimWorld shows it in the mod list: &lt;b&gt;, &lt;i&gt;, bullets and plain links.</summary>
    public static string ToRimWorld(string markdown) => new RimWorldRenderer().Render(markdown);

    /// <summary>Walks Markdig's syntax tree; subclasses decide how each element is written.</summary>
    private abstract class Renderer
    {
        public List<string> Warnings { get; } = [];

        public string Render(string markdown)
        {
            var text = Blocks(Markdig.Markdown.Parse(markdown, Pipeline), topLevel: true);
            return ExtraBlankLines().Replace(text, "\n\n").Trim();
        }

        /// <summary>
        /// Child blocks: a blank line apart at the top level (a single line break after a heading),
        /// on consecutive lines inside lists, quotes and table cells.
        /// </summary>
        protected string Blocks(ContainerBlock container, bool topLevel = false)
        {
            var blocks = container.ToList();
            var index = 0;
            return Sequence(blocks, ref index, topLevel, inDetails: false);
        }

        /// <summary>
        /// The blocks from <paramref name="index"/> on. A <c>&lt;details&gt;</c> HTML block opens a spoiler holding the blocks up to
        /// the block with <c>&lt;/details&gt;</c>, which is how Markdown shows what Steam hides in [spoiler].
        /// </summary>
        private string Sequence(List<Block> blocks, ref int index, bool topLevel, bool inDetails)
        {
            var builder = new StringBuilder();
            Block? previous = null;
            while (index < blocks.Count)
            {
                var block = blocks[index++];
                string text;
                if (block is HtmlBlock { Type: not HtmlBlockType.Comment } html && HtmlText(html) is var source && DetailsClose().IsMatch(source))
                {
                    if (inDetails)
                    {
                        return builder.ToString();
                    }

                    Warnings.Add("a closing </details> without an opening one is left out");
                    continue;
                }

                if (block is HtmlBlock { Type: not HtmlBlockType.Comment } open && DetailsOpen().Match(HtmlText(open)) is { Success: true } details)
                {
                    text = details.Groups[1].Success
                        ? Spoiler(Blocks(Markdig.Markdown.Parse(details.Groups[1].Value, Pipeline), topLevel: true))
                        : Spoiler(Sequence(blocks, ref index, topLevel: true, inDetails: true));
                }
                else
                {
                    text = Block(block);
                }

                if (text.Length == 0)
                {
                    continue;
                }

                if (previous is not null)
                {
                    builder.Append(topLevel && previous is not HeadingBlock ? "\n\n" : "\n");
                }

                builder.Append(text);
                previous = block;
            }

            return builder.ToString();
        }

        private static string HtmlText(HtmlBlock html) => html.Lines.ToString().Trim();

        private string Block(Block block) => block switch
        {
            HeadingBlock heading => Heading(heading.Level, Inlines(heading.Inline)),
            ParagraphBlock paragraph => Inlines(paragraph.Inline),
            ListBlock list => List(list),
            QuoteBlock quote => Quote(Blocks(quote)),
            CodeBlock code => CodeBlock(code.Lines.ToString().TrimEnd('\n')),
            ThematicBreakBlock => Rule(),
            HtmlBlock html => Html(html),
            Table table => Table(table),
            LinkReferenceDefinitionGroup => string.Empty,
            ContainerBlock container => Blocks(container),
            LeafBlock { Inline: not null } leaf => Inlines(leaf.Inline),
            _ => string.Empty,
        };

        private string Html(HtmlBlock html)
        {
            if (html.Type != HtmlBlockType.Comment)
            {
                Warnings.Add($"raw HTML is left out: {FirstLine(html.Lines.ToString())}");
            }

            return string.Empty;
        }

        protected string Inlines(ContainerInline? container)
        {
            var builder = new StringBuilder();
            if (container is null)
            {
                return string.Empty;
            }

            // Markdig splits plain text at characters such as '[', so neighbouring pieces are joined
            // before escaping; otherwise "[b]" would arrive as "[" and "b]" and never look like a tag.
            var text = new StringBuilder();
            foreach (var inline in container)
            {
                switch (inline)
                {
                    case LiteralInline literal:
                        text.Append(literal.Content.ToString());
                        break;
                    case HtmlEntityInline entity:
                        text.Append(entity.Transcoded.ToString());
                        break;
                    default:
                        FlushText();
                        builder.Append(Inline(inline));
                        break;
                }
            }

            FlushText();
            return builder.ToString();

            void FlushText()
            {
                if (text.Length > 0)
                {
                    builder.Append(Text(text.ToString()));
                    text.Clear();
                }
            }
        }

        private string Inline(Inline inline) => inline switch
        {
            CodeInline code => Code(code.Content),
            LineBreakInline lineBreak => lineBreak.IsHard ? "\n" : " ",
            AutolinkInline { IsEmail: true } email => Text(email.Url),
            AutolinkInline autolink => Link(autolink.Url, Text(autolink.Url)),
            LinkInline { IsImage: true } image => Image(image.Url ?? string.Empty, PlainText(image)),
            LinkInline link => Link(link.Url ?? string.Empty, Inlines(link)),
            EmphasisInline emphasis => Emphasis(emphasis.DelimiterChar, emphasis.DelimiterCount, Inlines(emphasis)),
            HtmlInline html => HtmlTag(html.Tag),
            ContainerInline container => Inlines(container),
            _ => string.Empty,
        };

        /// <summary>Inline HTML: &lt;br&gt; is a line break and &lt;u&gt; underlines; other tags are dropped, their text kept.</summary>
        private string HtmlTag(string tag)
        {
            if (LineBreakTag().IsMatch(tag))
            {
                return "\n";
            }

            return UnderlineTag().Match(tag) is { Success: true } match ? Underline(match.Groups[1].Length == 0) : string.Empty;
        }

        private string Emphasis(char delimiter, int count, string content) => content.Length == 0
            ? content
            : (delimiter, count) switch
            {
                ('~', 2) => Strike(content),
                ('*' or '_', >= 2) => Bold(content),
                ('*' or '_', 1) => Italic(content),
                _ => content,
            };

        /// <summary>The text of an inline container without any formatting, such as an image's alt text.</summary>
        protected static string PlainText(ContainerInline container)
        {
            var builder = new StringBuilder();
            foreach (var inline in container)
            {
                builder.Append(inline switch
                {
                    LiteralInline literal => literal.Content.ToString(),
                    CodeInline code => code.Content,
                    ContainerInline child => PlainText(child),
                    _ => string.Empty,
                });
            }

            return builder.ToString();
        }

        protected static bool IsWebUrl(string url) =>
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

        private static string FirstLine(string text) => text.Split('\n', 2)[0].Trim();

        protected abstract string Heading(int level, string content);
        protected abstract string List(ListBlock list);
        protected abstract string Quote(string content);
        protected abstract string CodeBlock(string code);
        protected abstract string Rule();
        protected abstract string Table(Table table);
        protected abstract string Text(string text);
        protected abstract string Code(string code);
        protected abstract string Link(string url, string content);
        protected abstract string Image(string url, string alt);
        protected abstract string Bold(string content);
        protected abstract string Italic(string content);
        protected abstract string Strike(string content);
        protected abstract string Underline(bool open);
        protected abstract string Spoiler(string content);
    }

    /// <summary>
    /// Steam's description BBCode: [h1]-[h3], [b], [i], [strike], [url], [img], [list]/[olist],
    /// [quote], [code], [hr], [table]. Line breaks are kept as written, so soft breaks become spaces.
    /// </summary>
    private sealed class SteamRenderer : Renderer
    {
        protected override string Heading(int level, string content) => $"[h{Math.Min(level, 3)}]{content}[/h{Math.Min(level, 3)}]";

        protected override string List(ListBlock list)
        {
            var tag = list.IsOrdered ? "olist" : "list";
            var builder = new StringBuilder($"[{tag}]\n");
            foreach (var item in list.OfType<ListItemBlock>())
            {
                builder.Append("[*]").Append(Blocks(item)).Append('\n');
            }

            return builder.Append($"[/{tag}]").ToString();
        }

        protected override string Quote(string content) => $"[quote]{content}[/quote]";

        protected override string CodeBlock(string code) => $"[code]{NoParse(code)}[/code]";

        protected override string Rule() => "[hr][/hr]";

        protected override string Table(Table table)
        {
            var builder = new StringBuilder("[table]\n");
            foreach (var row in table.OfType<TableRow>())
            {
                var cell = row.IsHeader ? "th" : "td";
                builder.Append("[tr]");
                foreach (var column in row.OfType<TableCell>())
                {
                    builder.Append($"[{cell}]").Append(Blocks(column)).Append($"[/{cell}]");
                }

                builder.Append("[/tr]\n");
            }

            return builder.Append("[/table]").ToString();
        }

        protected override string Text(string text) => NoParse(text);

        protected override string Code(string code) => NoParse(code);

        protected override string Link(string url, string content)
        {
            if (IsWebUrl(url))
            {
                return $"[url={EscapeUrl(url)}]{(content.Length == 0 ? NoParse(url) : content)}[/url]";
            }

            if (!url.StartsWith('#'))
            {
                Warnings.Add($"the link to '{url}' is not an http(s) URL; only its text is kept");
            }

            return content;
        }

        protected override string Image(string url, string alt)
        {
            if (IsWebUrl(url))
            {
                return $"[img]{EscapeUrl(url)}[/img]";
            }

            Warnings.Add($"the image '{url}' is not an http(s) URL; it is left out");
            return string.Empty;
        }

        protected override string Bold(string content) => $"[b]{content}[/b]";
        protected override string Italic(string content) => $"[i]{content}[/i]";
        protected override string Strike(string content) => $"[strike]{content}[/strike]";
        protected override string Underline(bool open) => open ? "[u]" : "[/u]";
        protected override string Spoiler(string content) => content.Length == 0 ? string.Empty : $"[spoiler]{content}[/spoiler]";

        /// <summary>Text that Steam would read as a tag, such as [b] or [/url], is shown literally.</summary>
        private static string NoParse(string text) => SteamTag().IsMatch(text) ? $"[noparse]{text}[/noparse]" : text;

        private static string EscapeUrl(string url) => url.Replace("[", "%5B", StringComparison.Ordinal).Replace("]", "%5D", StringComparison.Ordinal);
    }

    /// <summary>
    /// RimWorld's mod list draws the description with Unity rich text: &lt;b&gt; and &lt;i&gt; work, links do not,
    /// so lists become bullets and links show their URL.
    /// </summary>
    private sealed class RimWorldRenderer : Renderer
    {
        private const string Indent = "    ";

        protected override string Heading(int level, string content) => Bold(content);

        protected override string List(ListBlock list)
        {
            var lines = new List<string>();
            var number = int.TryParse(list.OrderedStart, out var start) ? start : 1;
            foreach (var item in list.OfType<ListItemBlock>())
            {
                var bullet = list.IsOrdered ? $"{number++}. " : "• ";
                var itemLines = Blocks(item).Split('\n');
                lines.Add(bullet + itemLines[0]);
                lines.AddRange(itemLines.Skip(1).Select(line => line.Length == 0 ? line : Indent + line));
            }

            return string.Join('\n', lines);
        }

        protected override string Quote(string content) => Italic(content);

        protected override string CodeBlock(string code) => code;

        protected override string Rule() => new('—', 16);

        protected override string Table(Table table) => string.Join(
            '\n',
            table.OfType<TableRow>().Select(row =>
            {
                var cells = string.Join(" | ", row.OfType<TableCell>().Select(cell => Blocks(cell).Replace('\n', ' ')));
                return row.IsHeader ? Bold(cells) : cells;
            }));

        protected override string Text(string text) => text;

        protected override string Code(string code) => code;

        protected override string Link(string url, string content) =>
            IsWebUrl(url) && content.Length > 0 && content != url ? $"{content} ({url})" : content;

        // Images cannot be shown in the mod list.
        protected override string Image(string url, string alt) => string.Empty;

        protected override string Bold(string content) => $"<b>{content}</b>";
        protected override string Italic(string content) => $"<i>{content}</i>";
        protected override string Strike(string content) => content;

        // Unity's rich text has neither: the underlined text is shown plain, and a spoiler is not hidden.
        protected override string Underline(bool open) => string.Empty;
        protected override string Spoiler(string content) => content;
    }

    [GeneratedRegex(@"^# .*$", RegexOptions.Multiline)]
    private static partial Regex Title();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();

    [GeneratedRegex(@"^<(/?)(?:u|ins)\s*>$", RegexOptions.IgnoreCase)]
    private static partial Regex UnderlineTag();

    /// <summary>&lt;details&gt; with an optional &lt;summary&gt;; group 1 is the content when the whole spoiler is in the one block.</summary>
    [GeneratedRegex(@"^<details(?:\s[^>]*)?>\s*(?:<summary(?:\s[^>]*)?>.*?</summary>\s*)?(?:(.*?)\s*</details>)?$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex DetailsOpen();

    [GeneratedRegex(@"^</details\s*>$", RegexOptions.IgnoreCase)]
    private static partial Regex DetailsClose();

    [GeneratedRegex(@"^<br\s*/?>$", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex(@"\[/?(h[1-6]|b|i|u|s|strike|spoiler|noparse|hr|url|img|list|olist|\*|quote|code|table|tr|th|td|previewyoutube)(=[^\]]*)?\]", RegexOptions.IgnoreCase)]
    private static partial Regex SteamTag();
}
