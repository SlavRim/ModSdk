using System.Text;
using System.Text.RegularExpressions;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// Converts a Steam Workshop description (Steam BBCode) to Markdown, the reverse of
/// <see cref="ReadmeDescription.ToSteam(string)"/>, so a description written on Steam can live in README.md.
/// </summary>
public static partial class SteamBBCode
{
    private static readonly HashSet<string> KnownTags = new(StringComparer.Ordinal)
    {
        "h1", "h2", "h3", "b", "i", "u", "s", "strike", "spoiler", "noparse", "hr", "url", "img",
        "list", "olist", "*", "quote", "code", "table", "tr", "th", "td", "previewyoutube",
    };

    private static readonly HashSet<string> BlockTags = new(StringComparer.Ordinal)
    {
        "h1", "h2", "h3", "hr", "list", "olist", "quote", "code", "table", "previewyoutube", "spoiler",
    };

    /// <summary>Markdown for <paramref name="bbcode"/>. Warnings list what Markdown cannot carry over.</summary>
    public static string ToMarkdown(string bbcode, out IReadOnlyList<string> warnings)
    {
        var root = Parse(bbcode.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
        var writer = new Writer();
        var markdown = writer.Blocks(root.Children, tight: false);
        warnings = writer.Warnings.Distinct(StringComparer.Ordinal).ToArray();
        return ExtraBlankLines().Replace(markdown, "\n\n").Trim();
    }

    public static string ToMarkdown(string bbcode) => ToMarkdown(bbcode, out _);

    /// <summary>
    /// <paramref name="bbcode"/> with the differences that do not change the page removed, to compare two descriptions:
    /// line endings, spaces around line breaks, <c>[img=URL]</c> against <c>[img]URL[/img]</c>, and line breaks next to
    /// headings, lists, rules, quotes, code and tables, where Steam starts a new line anyway.
    /// </summary>
    public static string Canonical(string bbcode)
    {
        var text = bbcode.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        text = ImageSource().Replace(text, "[img]$1[/img]");
        text = SpacesAroundLineBreak().Replace(text, "\n");
        text = BlockTagSpacing().Replace(text, "$1");
        return ExtraBlankLines().Replace(text, "\n\n").Trim();
    }

    private sealed class Node(string name, string? argument = null, string? text = null)
    {
        public string Name { get; } = name;
        public string? Argument { get; } = argument;
        public string? Text { get; } = text;
        public List<Node> Children { get; } = [];
        public bool IsText => Text is not null;
    }

    private static Node Parse(string input)
    {
        var root = new Node("#root");
        var stack = new List<Node> { root };
        var position = 0;

        void AddText(string text)
        {
            if (text.Length > 0)
            {
                stack[^1].Children.Add(new Node(string.Empty, text: text));
            }
        }

        foreach (Match match in Tag().Matches(input))
        {
            var name = match.Groups[2].Value.ToLowerInvariant();
            if (match.Index < position || !KnownTags.Contains(name))
            {
                continue;
            }

            AddText(input[position..match.Index]);
            position = match.Index + match.Length;
            var closing = match.Groups[1].Length > 0;
            var argument = match.Groups[3].Success ? match.Groups[3].Value.TrimStart('=', ' ').Trim() : null;

            if (closing)
            {
                var index = stack.FindLastIndex(node => node.Name == name);
                if (index > 0)
                {
                    stack.RemoveRange(index, stack.Count - index);
                }
                else if (name != "hr")
                {
                    AddText(match.Value);
                }

                continue;
            }

            if (name == "*")
            {
                var list = stack.FindLastIndex(node => node.Name is "list" or "olist");
                if (list < 0)
                {
                    AddText(match.Value);
                    continue;
                }

                stack.RemoveRange(list + 1, stack.Count - list - 1);
            }

            var child = new Node(name, argument);
            stack[^1].Children.Add(child);

            // Steam also takes [img=URL], with or without a closing [/img]; the URL is then in the tag.
            if (name == "img" && !string.IsNullOrEmpty(argument))
            {
                if (input.AsSpan(position).StartsWith("[/img]", StringComparison.OrdinalIgnoreCase))
                {
                    position += "[/img]".Length;
                }

                continue;
            }

            if (name == "noparse")
            {
                var end = input.IndexOf("[/noparse]", position, StringComparison.OrdinalIgnoreCase);
                var raw = end < 0 ? input[position..] : input[position..end];
                child.Children.Add(new Node(string.Empty, text: raw));
                position = end < 0 ? input.Length : end + "[/noparse]".Length;
            }
            else if (name != "hr")
            {
                stack.Add(child);
            }
        }

        AddText(input[position..]);
        return root;
    }

    private sealed class Writer
    {
        public List<string> Warnings { get; } = [];

        /// <summary>Block nodes and the runs of text around them. Items of a <paramref name="tight"/> list are one line apart.</summary>
        public string Blocks(IEnumerable<Node> nodes, bool tight)
        {
            var blocks = new List<(string Text, bool IsList)>();
            var inline = new StringBuilder();

            void Flush()
            {
                var text = inline.ToString();
                inline.Clear();
                foreach (var paragraph in BlankLine().Split(text))
                {
                    if (paragraph.Trim().Length > 0)
                    {
                        blocks.Add((Paragraph(paragraph), false));
                    }
                }
            }

            void Add(Node node)
            {
                if (node.IsText)
                {
                    inline.Append(Text(node.Text!));
                }
                else if (BlockTags.Contains(node.Name))
                {
                    Flush();
                    var text = Block(node);
                    if (text.Length > 0)
                    {
                        blocks.Add((text, node.Name is "list" or "olist"));
                    }
                }
                else if (HasBlock(node))
                {
                    Warnings.Add($"[{node.Name}] around a heading, list, quote or table is dropped");
                    foreach (var child in node.Children)
                    {
                        Add(child);
                    }
                }
                else
                {
                    inline.Append(Inline(node));
                }
            }

            foreach (var node in nodes)
            {
                Add(node);
            }

            Flush();

            var builder = new StringBuilder();
            for (var i = 0; i < blocks.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(tight && blocks[i].IsList ? "\n" : "\n\n");
                }

                builder.Append(blocks[i].Text);
            }

            return builder.ToString();
        }

        private static bool HasBlock(Node node) =>
            node.Children.Any(child => !child.IsText && (BlockTags.Contains(child.Name) || HasBlock(child)));

        private string Block(Node node)
        {
            switch (node.Name)
            {
                case "h1" or "h2" or "h3":
                    var content = Inlines(node.Children).Replace('\n', ' ').Trim();
                    return content.Length == 0 ? string.Empty : $"{new string('#', node.Name[1] - '0')} {content}";
                case "hr":
                    return "---";
                case "list" or "olist":
                    return List(node);
                case "quote":
                    var quoted = Blocks(node.Children, tight: false);
                    if (node.Argument is { Length: > 0 } author)
                    {
                        quoted = $"**{Text(author)}** wrote:\n\n{quoted}";
                    }

                    return quoted.Length == 0 ? string.Empty : string.Join('\n', quoted.Split('\n').Select(line => line.Length == 0 ? ">" : "> " + line));
                case "code":
                    var code = Raw(node).Trim('\n');
                    var fence = new string('`', Math.Max(3, LongestBacktickRun(code) + 1));
                    return $"{fence}\n{code}\n{fence}";
                case "table":
                    return Table(node);
                case "spoiler":
                    var hidden = Blocks(node.Children, tight: false);
                    return hidden.Length == 0 ? string.Empty : $"<details>\n<summary>Spoiler</summary>\n\n{hidden}\n\n</details>";
                case "previewyoutube":
                    var id = (node.Argument ?? string.Empty).Split(';')[0].Trim();
                    Warnings.Add("a YouTube preview became a plain link");
                    return id.Length == 0 ? string.Empty : $"[YouTube video](https://www.youtube.com/watch?v={id})";
                default:
                    return string.Empty;
            }
        }

        private string List(Node list)
        {
            var ordered = list.Name == "olist";
            var lines = new List<string>();
            var number = 1;
            foreach (var item in list.Children.Where(child => child.Name == "*"))
            {
                var bullet = ordered ? $"{number++}. " : "- ";
                var itemLines = Blocks(item.Children, tight: true).Split('\n');
                lines.Add((bullet + itemLines[0]).TrimEnd());
                lines.AddRange(itemLines.Skip(1).Select(line => line.Length == 0 ? line : new string(' ', bullet.Length) + line));
            }

            return string.Join('\n', lines);
        }

        private string Table(Node table)
        {
            var rows = table.Children
                .Where(child => child.Name == "tr")
                .Select(row => (
                    Header: row.Children.Any(cell => cell.Name == "th"),
                    Cells: row.Children
                        .Where(cell => cell.Name is "th" or "td")
                        .Select(cell => Inlines(cell.Children).Trim().Replace("\n", "<br>", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal))
                        .ToList()))
                .Where(row => row.Cells.Count > 0)
                .ToList();
            if (rows.Count == 0)
            {
                return string.Empty;
            }

            var columns = rows.Max(row => row.Cells.Count);
            var header = rows[0].Header ? rows[0].Cells : Enumerable.Repeat(string.Empty, columns).ToList();
            var body = rows[0].Header ? rows.Skip(1) : rows;

            string Row(List<string> cells) => "| " + string.Join(" | ", cells.Concat(Enumerable.Repeat(string.Empty, columns - cells.Count)).Select(cell => cell)) + " |";

            var builder = new StringBuilder(Row(header));
            builder.Append("\n|").Append(string.Concat(Enumerable.Repeat("---|", columns)));
            foreach (var row in body)
            {
                builder.Append('\n').Append(Row(row.Cells));
            }

            return builder.ToString();
        }

        private string Inlines(IEnumerable<Node> nodes)
        {
            var builder = new StringBuilder();
            foreach (var node in nodes)
            {
                builder.Append(node.IsText ? Text(node.Text!) : Inline(node));
            }

            return builder.ToString();
        }

        private string Inline(Node node)
        {
            switch (node.Name)
            {
                case "b":
                    return Wrap("**", "**", Inlines(node.Children));
                case "i":
                    return Wrap("*", "*", Inlines(node.Children));
                case "s" or "strike":
                    return Wrap("~~", "~~", Inlines(node.Children));
                case "u":
                    return Wrap("<u>", "</u>", Inlines(node.Children));
                case "noparse":
                    return CodeSpan(Raw(node));
                case "url":
                    return Link(node);
                case "img":
                    var url = AssumeHttps((node.Argument is { Length: > 0 } source ? source : Raw(node)).Trim());
                    if (url.Length == 0)
                    {
                        return string.Empty;
                    }

                    if (!IsWebUrl(url))
                    {
                        Warnings.Add($"the image '{url}' is not an http(s) URL; the README will not show it");
                    }

                    return $"![]({Destination(url)})";
                default:
                    // Block tags nested where only text fits, and tags outside their parent (a stray [td]): keep the text.
                    return Inlines(node.Children);
            }
        }

        private string Link(Node node)
        {
            var text = Inlines(node.Children);
            var url = AssumeHttps((node.Argument is { Length: > 0 } argument ? argument : Raw(node)).Trim());
            if (url.Length == 0)
            {
                return text;
            }

            if (!IsWebUrl(url))
            {
                Warnings.Add($"the link to '{url}' is not an http(s) URL; it will not work in the README");
            }

            var plain = text.Trim();
            return plain.Length == 0 || plain == Text(url)
                ? $"<{url.Replace(" ", "%20", StringComparison.Ordinal)}>"
                : $"[{plain}]({Destination(url)})";
        }

        private static string Destination(string url) =>
            url.Replace(" ", "%20", StringComparison.Ordinal).Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal);

        /// <summary>Wraps <paramref name="content"/>, keeping the spaces around it outside the marks, where Markdown needs them.</summary>
        private static string Wrap(string open, string close, string content)
        {
            var trimmed = content.Trim();
            if (trimmed.Length == 0)
            {
                return content;
            }

            var start = content.Length - content.TrimStart().Length;
            var end = content.Length - content.TrimEnd().Length;
            return content[..start] + open + trimmed + close + content[^end..];
        }

        /// <summary>The text under a node as written, without tags.</summary>
        private static string Raw(Node node) =>
            string.Concat(node.Children.Select(child => child.IsText ? child.Text : Raw(child)));

        /// <summary>Text shown literally, as [noparse] does: a code span, so brackets and asterisks need no escaping.</summary>
        private static string CodeSpan(string text)
        {
            if (text.Length == 0 || text.Contains('\n'))
            {
                return Text(text);
            }

            var fence = new string('`', LongestBacktickRun(text) + 1);
            var pad = text.StartsWith('`') || text.EndsWith('`') ? " " : string.Empty;
            return $"{fence}{pad}{text}{pad}{fence}";
        }

        private static int LongestBacktickRun(string text) =>
            Backticks().Matches(text).Select(match => match.Length).DefaultIfEmpty(0).Max();

        /// <summary>Steam accepts links without a protocol; assume https for those so they work in the README.</summary>
        private static string AssumeHttps(string url)
        {
            if (url.Length == 0 || url[0] is '#' or '/' or '.' or '{' || url.Contains("://", StringComparison.Ordinal) ||
                url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }

            return "https://" + url;
        }

        private static bool IsWebUrl(string url) =>
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// One paragraph: Steam keeps every line break as written, so each one becomes a hard break, and a line that
        /// Markdown would take for a heading, quote or list is escaped.
        /// </summary>
        private static string Paragraph(string text) =>
            string.Join("\\\n", text.Trim(' ', '\t', '\n').Split('\n').Select(line => LineStart().Replace(TrimLine(line), EscapeLineStart)));

        /// <summary>
        /// The line without its surrounding spaces. Some pages indent with no-break spaces, which Markdown would drop,
        /// so leading ones are written as &amp;nbsp;.
        /// </summary>
        private static string TrimLine(string line)
        {
            var trimmed = line.Trim(' ', '\t', '\r');
            var indent = trimmed.Length - trimmed.TrimStart('\u00a0').Length;
            return string.Concat(Enumerable.Repeat("&nbsp;", indent)) + trimmed[indent..].Trim(' ', '\t');
        }

        /// <summary>Puts the backslash before the character that makes the line a block: the '.' of "1.", else the first one.</summary>
        private static string EscapeLineStart(Match match)
        {
            var marker = match.Groups[2].Value;
            var at = char.IsDigit(marker[0]) ? marker.Length - 1 : 0;
            return match.Groups[1].Value + marker[..at] + "\\" + marker[at..];
        }

        private static string Text(string text)
        {
            var builder = new StringBuilder();
            var position = 0;
            foreach (Match url in BareUrl().Matches(text))
            {
                builder.Append(Escape(text[position..url.Index])).Append(url.Value);
                position = url.Index + url.Length;
            }

            return builder.Append(Escape(text[position..])).ToString();
        }

        private static string Escape(string text)
        {
            var builder = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                switch (c)
                {
                    case '\\' or '*' or '[' or ']' or '`' or '<' or '~':
                        builder.Append('\\').Append(c);
                        break;
                    case '_' when !(i > 0 && char.IsLetterOrDigit(text[i - 1]) && i + 1 < text.Length && char.IsLetterOrDigit(text[i + 1])):
                        builder.Append("\\_");
                        break;
                    case '&' when Entity().IsMatch(text.AsSpan(i).ToString()):
                        builder.Append("\\&");
                        break;
                    default:
                        builder.Append(c);
                        break;
                }
            }

            return builder.ToString();
        }
    }

    [GeneratedRegex(@"\[(/?)([A-Za-z0-9*]+)([= ][^\]]*)?\]")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\[img=([^\]\s]+)\](?:\[/img\])?", RegexOptions.IgnoreCase)]
    private static partial Regex ImageSource();

    [GeneratedRegex(@"[ \t]*\n[ \t]*")]
    private static partial Regex SpacesAroundLineBreak();

    [GeneratedRegex(@"\n*(\[/?(?:h[1-3]|list|olist|quote|code|table|tr|th|td|hr|spoiler)(?:=[^\]]*)?\]|\[\*\])[ \n]*", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTagSpacing();

    [GeneratedRegex(@"\n[ \t]*\n[ \t\n]*")]
    private static partial Regex BlankLine();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();

    [GeneratedRegex("`+")]
    private static partial Regex Backticks();

    [GeneratedRegex(@"https?://[^\s\[\]<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrl();

    [GeneratedRegex(@"^&(#\d+|#[xX][0-9a-fA-F]+|[A-Za-z][A-Za-z0-9]*);")]
    private static partial Regex Entity();

    [GeneratedRegex(@"^(\s*)(#{1,6}(?=\s|$)|>|[-+](?=\s|$)|\d+[.)](?=\s|$)|-+$|=+$)")]
    private static partial Regex LineStart();
}
