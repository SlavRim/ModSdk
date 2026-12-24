# Workshop description from the README

A mod can keep its description in `README.md`, written in Markdown, instead of in
`Assets/About/About.xml`. The tool converts it for the two places it is shown:

| Where | Format | Written by |
|---|---|---|
| Steam Workshop page | Steam BBCode | `rim-mod-tool publish` |
| In-game mod list (`About.xml` `<description>`) | Unity rich text | `rim-mod-tool sync` |

## Turning it on

Wrap the part of the README that is the description in `DESCRIPTION` markers:

```markdown
# MyMod

<!-- DESCRIPTION:START -->
Adds **better** guns. See the [wiki](https://example.com/wiki).

## Features

- Guns
- Hats
<!-- DESCRIPTION:END -->

## Building
...
```

- Everything outside the markers (build notes, contributor docs) stays out of the
  description.
- Several marked sections are joined in order, separated by a blank line.
- A start marker without an end marker, or an end marker without a start marker, is an
  error: `sync` and `publish` stop instead of guessing.
- The [version table](versions.md) (`VERSIONS` markers) may sit inside the description;
  `sync` updates the table first, so the description always shows the current one.

**Without the markers nothing changes.** `sync` leaves `About.xml`'s `<description>` as
you wrote it, and `publish` uploads that text unconverted.

## Starting from the Steam page

If the mod's Steam page already has a description worth keeping, take it into the README
instead of rewriting it:

```text
rim-mod-tool pull-description
```

It reads the description of the Workshop item in `About/PublishedFileId.txt` (`--id` names
another item; the Steam client must be running), converts it from Steam BBCode to Markdown
and writes it between the `DESCRIPTION` markers, replacing what is there. A README without
markers gets them under its title. Then `sync` copies it to `About.xml`, and `publish
--sync-metadata` uploads it again converted to BBCode. `--print` shows the Markdown without
touching the README, and `--from-file FILE` converts BBCode from a file (such as text copied
from the Workshop page's edit form) without Steam.

The command converts the result back to BBCode and says whether it matches the page (spacing next to headings, lists and rules aside). If
not, `publish --sync-metadata` would change the page a little; check with `publish --dry-run
--only-sync --sync-metadata`, or run `rim-mod-tool ignore description` to leave the page alone.

| Steam BBCode | Markdown |
|---|---|
| `[h1]`, `[h2]`, `[h3]` | `#`, `##`, `###` |
| `[b]`, `[i]`, `[strike]` (or `[s]`) | `**bold**`, `*italic*`, `~~strike~~` |
| `[url=…]text[/url]`, `[url]…[/url]` | `[text](…)`, `<…>` |
| `[img]…[/img]` | `![](…)` |
| `[list]` / `[olist]` with `[*]` | `- item` / `1. item`, nested lists indented |
| `[quote]`, `[quote=Name]` | `> quote`, with `**Name** wrote:` first |
| `[code]` | A fenced code block |
| `[noparse]` | A code span |
| `[hr]` | `---` |
| `[table]`, `[tr]`, `[th]`, `[td]` | A pipe table (an empty header row when there is no `[th]`) |
| `[previewyoutube=ID]` | A link to the video (warning) |
| `[u]` | `<u>text</u>` (see [HTML for what Markdown lacks](#html-for-what-markdown-lacks)) |
| `[spoiler]` | A `<details>` block (same) |
| `[img=URL]`, with or without `[/img]` | `![](URL)`, like `[img]URL[/img]` |

Steam keeps every line break, so each one becomes a Markdown hard break (a trailing `\`).
No-break spaces that indent a line are written as `&nbsp;`.
Characters Markdown would read as formatting (`*`, `[`, a line starting with `#`, …) are
escaped. Unknown or unmatched `[tags]` are kept as text.

## What each command does

- **`rim-mod-tool sync`** converts the section to Unity rich text and writes it to
  `About.xml` `<description>`, in a CDATA block so the `<b>` and `<i>` tags stay
  readable. Edit the README, not `About.xml`: the next `sync` overwrites the description.
- **`rim-mod-tool sync --check`** fails when `About.xml` no longer matches the README.
  `publish` runs the same check, so a stale description cannot be published.
- **`rim-mod-tool publish`** converts the section to Steam BBCode and uploads it as the
  Workshop description. As with a hand-written description, it is only sent with
  `--create` or `--sync-metadata`; otherwise the Workshop keeps its current description. `rim-mod-tool ignore description` (a
  `description.ignore` file in the mod root) stops even that: the description of an
  existing item is never sent or checked (the title and tags still sync).
  The 8000-character limit applies to the converted BBCode.
- **`rim-mod-tool publish --dry-run`** prints the converted BBCode, so you can check it
  before uploading. Conversion warnings are printed as `warning: README.md description: …`.

## How the conversion works

1. The Markdown between the markers is parsed by [Markdig](https://github.com/xoofx/markdig)
   following [CommonMark](https://commonmark.org/), plus two GitHub extensions: pipe
   tables and `~~strikethrough~~`.
2. Each element of the parsed document is written in the target format, as listed below.
3. At the top level, blocks are separated by a blank line, with a single line break after
   a heading. Inside lists, quotes and table cells, blocks are on consecutive lines. Runs
   of blank lines collapse to one, and leading and trailing whitespace is trimmed.

## Supported Markdown

### Blocks

| Markdown | Steam (Workshop) | In-game (`About.xml`) |
|---|---|---|
| `# Heading 1` | `[h1]Heading 1[/h1]` | `<b>Heading 1</b>` |
| `## Heading 2` | `[h2]…[/h2]` | `<b>…</b>` |
| `### Heading 3` to `###### Heading 6` | `[h3]…[/h3]` (Steam has three levels) | `<b>…</b>` |
| Setext headings (`===` / `---` underline) | Same as `#` / `##` | `<b>…</b>` |
| Paragraph | Text | Text |
| `- item`, `* item`, `+ item` | `[list]` with `[*]item` | `• item` |
| `1. item` | `[olist]` with `[*]item`; Steam always numbers from 1 | `1. item`, numbered from the list's start number |
| Nested lists | Nested `[list]` / `[olist]` | Indented 4 spaces |
| `> quote` | `[quote]…[/quote]` | `<i>…</i>` |
| Fenced (` ``` `) or indented code block | `[code]…[/code]` | The code as plain lines |
| `---`, `***`, `___` | `[hr][/hr]` | `————————————————` |
| Pipe table | `[table]`, `[tr]`, `[th]` for the header row, `[td]` for the rest | One line per row, cells joined by ` \| `, header row in bold |

### Inline

| Markdown | Steam (Workshop) | In-game (`About.xml`) |
|---|---|---|
| `**bold**`, `__bold__` | `[b]bold[/b]` | `<b>bold</b>` |
| `*italic*`, `_italic_` | `[i]italic[/i]` | `<i>italic</i>` |
| `~~strike~~` | `[strike]strike[/strike]` | `strike` (Unity cannot strike through) |
| `` `code` `` | `code` | `code` |
| `[text](https://…)` | `[url=https://…]text[/url]` | `text (https://…)` |
| `[https://…](https://…)` (text is the URL) | `[url=…]…[/url]` | `https://…` once |
| `<https://…>` | `[url=…]https://…[/url]` | `https://…` |
| A bare `https://…` in text | Left as is; Steam links it | Left as is |
| `<mail@example.com>` | `mail@example.com` | `mail@example.com` |
| `![alt](https://…/image.png)` | `[img]https://…/image.png[/img]` | Left out |
| `[![badge](https://…/b.svg)](https://…)` | `[url=…][img]…[/img][/url]` | Left out |
| Hard line break (two trailing spaces or `\`) | Line break | Line break |
| A line break inside a paragraph | A space | A space |
| `<br>`, `<br/>`, `<br />` | Line break | Line break |
| `&amp;`, `&copy;`, `&#169;` … | The character | The character |
| Backslash escapes (`\*`, `\[`) | The character | The character |
| Reference links (`[text][ref]` with `[ref]: https://…`) | As an inline link | As an inline link |

### Steam-specific escaping

- Text that Steam would read as one of its tags, such as `[b]`, `[/url]`, `[*]` or
  `[h1]`, is wrapped in `[noparse]…[/noparse]` so it shows literally. Text such as
  `[1.6]` is not a Steam tag and is left alone.
- `[` and `]` in link and image URLs are percent-encoded (`%5B`, `%5D`) so they cannot
  end the `[url=…]` tag early.

## HTML for what Markdown lacks

Underline and spoilers have no Markdown syntax, so the README writes them as HTML. GitHub
shows both, and the conversion reads them back, so `pull-description` and `publish` agree:

````markdown
Some <u>underlined</u> text.

<details>
<summary>Spoiler</summary>

Hidden **Markdown** text.

</details>
````

| README | Steam (Workshop) | In-game (`About.xml`) |
|---|---|---|
| `<u>text</u>` (or `<ins>`) | `[u]text[/u]` | `text` |
| `<details>` … `</details>` | `[spoiler]…[/spoiler]` | The content, not hidden |

- Leave a blank line after `<summary>` and before `</details>` so the content is Markdown.
  Without blank lines, everything between `<details>` and `</details>` is also read as Markdown.
- Steam has no spoiler title, so the `<summary>` text is only for readers of the README.
- A spoiler is a block: one in the middle of a sentence ends the paragraph.

## Not supported

| Markdown | What happens | Warning |
|---|---|---|
| Link to a relative path (`[docs](docs/usage.md)`) | Only the text is kept: Steam cannot resolve paths in your repository | Yes (Steam) |
| Link to an anchor (`[below](#usage)`) | Only the text is kept | No |
| Link with another scheme (`mailto:`, `steam://`, …) | Only the text is kept | Yes (Steam) |
| Image with a relative path (`![shot](images/shot.png)`) | Left out | Yes (Steam) |
| Raw HTML blocks (`<p align="center">`, `<div>`, …) | The HTML is left out. Markdown separated from the tags by blank lines (as inside a `<details>`) is still converted | Yes |
| HTML comments (`<!-- … -->`) | Left out | No |
| Inline HTML tags other than `<br>` and `<u>` (`<kbd>`, `<sub>`, `<span>`, …) | The tag is dropped, the text inside it is kept | No |
| Task lists (`- [ ] todo`) | A normal list item showing a literal `[ ]` | No |
| Footnotes, definition lists, abbreviations | Shown as plain text | No |
| Emoji shortcodes (`:smile:`) | Shown as written; Unicode emoji work | No |
| Math (`$x^2$`) | Shown as written | No |
| Subscript, superscript, highlight (`~x~`, `^x^`, `==x==`) | Shown as written | No |
| Alerts (`> [!NOTE]`) | A normal quote starting with `[!NOTE]` | No |
| Image size or alignment | Not expressible in Markdown; use an image already sized for Steam | — |

Steam BBCode `[previewyoutube]` has no Markdown equivalent and cannot be produced.

Links and images must use absolute `http://` or `https://` URLs to survive the
conversion. For an image in your repository, link to its raw URL, for example
`https://raw.githubusercontent.com/<owner>/<repo>/main/images/shot.png`.

## In-game limits

RimWorld draws the description with Unity's rich text, which supports bold and italics
but no links, images, headings or lists. So:

- links show their URL in parentheses after the text;
- images, including badges, are left out;
- headings are bold text;
- lists use `•` bullets or numbers, with nested items indented;
- quotes are italic;
- table rows are single lines.

## Example

This README section:

````markdown
<!-- DESCRIPTION:START -->
# My Mod

Adds **better** guns. See [the wiki](https://example.com/wiki).

## Features

- Guns
- Hats
  1. Top hat
  2. Cowboy hat

> Requires ~~Harmony 1.x~~ Harmony 2.

![Banner](https://example.com/banner.png)
<!-- DESCRIPTION:END -->
````

Becomes, on the Workshop:

```text
[h1]My Mod[/h1]
Adds [b]better[/b] guns. See [url=https://example.com/wiki]the wiki[/url].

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

[img]https://example.com/banner.png[/img]
```

And in `About.xml`:

```xml
<description><![CDATA[<b>My Mod</b>
Adds <b>better</b> guns. See the wiki (https://example.com/wiki).

<b>Features</b>
• Guns
• Hats
    1. Top hat
    2. Cowboy hat

<i>Requires Harmony 1.x Harmony 2.</i>]]></description>
```
