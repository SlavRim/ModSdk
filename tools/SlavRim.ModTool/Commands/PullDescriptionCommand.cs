using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Commands;

/// <summary>
/// Takes the description of a mod's Steam Workshop page as Markdown into README.md, for mods whose Steam page is the
/// well-made one: from then on sync and publish produce the same page from the README.
/// </summary>
public static class PullDescriptionCommand
{
    private static readonly Option<ulong?> Id = new("--id")
    {
        Description = "The Workshop item to read. Defaults to the id in About/PublishedFileId.txt.",
        HelpName = "ID",
    };

    private static readonly Option<FileInfo?> FromFile = new("--from-file")
    {
        Description = "Convert Steam BBCode from a file (for example text copied from the Workshop page's edit form) instead of reading the Workshop item. Does not need Steam.",
        HelpName = "FILE",
    };

    private static readonly Option<bool> Print = new("--print")
    {
        Description = "Print the Markdown instead of writing it to README.md.",
    };

    public static Command Create() =>
        new Command("pull-description", $"Read the description of the mod's Steam Workshop item, convert it from Steam BBCode to Markdown and write it to README.md between the {ReadmeDescription.StartMarker} and {ReadmeDescription.EndMarker} markers (added under the title when the README has none), replacing what is there. " +
                                        "sync and publish then use it, so the Workshop page and the in-game description stay as they were on Steam. Needs the Steam client running and logged in to an account that owns RimWorld, unless --from-file is used.")
            .With(Id, FromFile, Print)
            .WithAction(result =>
            {
                var repo = CommonOptions.Repo(result);
                var file = result.GetValue(FromFile);
                var id = result.GetValue(Id);
                if (file is not null && id is not null)
                {
                    throw new ToolException("--from-file and --id are alternatives: one reads a file, the other the Workshop item.");
                }

                return Run(repo, file is not null ? () => File.ReadAllText(file.FullName) : () => Fetch(repo, id), result.GetValue(Print));
            });

    /// <param name="read">Gets the Steam BBCode to convert.</param>
    public static int Run(RepoLayout repo, Func<string> read, bool print)
    {
        var bbcode = read();
        if (string.IsNullOrWhiteSpace(bbcode))
        {
            throw new ToolException("The Workshop description is empty; nothing to convert.");
        }

        var markdown = SteamBBCode.ToMarkdown(bbcode, out var warnings);
        foreach (var warning in warnings)
        {
            Console.Error.WriteLine($"warning: Workshop description: {warning}.");
        }

        // What publish --sync-metadata would send for this README, compared with what Steam has now.
        var roundTrip = ReadmeDescription.ToSteam(markdown);
        var identical = SteamBBCode.Canonical(roundTrip) == SteamBBCode.Canonical(bbcode);

        if (print)
        {
            Console.WriteLine(markdown);
            return 0;
        }

        var readme = File.Exists(repo.ReadmeFile) ? File.ReadAllText(repo.ReadmeFile) : string.Empty;
        var updated = ReadmeDescription.Replace(readme, markdown);
        if (readme.Contains("\r\n", StringComparison.Ordinal))
        {
            updated = updated.Replace("\n", "\r\n", StringComparison.Ordinal);
        }

        if (updated == readme)
        {
            Console.WriteLine("README.md already has this description.");
        }
        else
        {
            File.WriteAllText(repo.ReadmeFile, updated);
            Console.WriteLine($"Wrote the description to {repo.ReadmeFile} ({markdown.Length:N0} characters of Markdown).");
        }

        Console.WriteLine();
        if (identical)
        {
            Console.WriteLine("Converted back to BBCode it matches the Workshop page (apart from spacing next to headings, lists and rules).");
            Console.WriteLine("`rim-mod-tool publish --sync-metadata` keeps the page as it is.");
        }
        else
        {
            Console.WriteLine("Converted back to BBCode it differs from the Workshop page (see the warnings above).");
            Console.WriteLine("`rim-mod-tool publish --sync-metadata` would change the page.");
            Console.WriteLine("See what it would send:");
            Console.WriteLine("  `rim-mod-tool publish --dry-run --only-sync --sync-metadata`");
            Console.WriteLine("Or leave the page alone:");
            Console.WriteLine("  `rim-mod-tool ignore description`");
        }

        Console.WriteLine();
        Console.WriteLine("Next, update the description in About.xml:");
        Console.WriteLine("  `rim-mod-tool sync`");
        return 0;
    }

    private static string Fetch(RepoLayout repo, ulong? id)
    {
        var itemId = id ?? PublishedFileIdFile.Read(Path.Combine(repo.StaticProperties().AssetsDir, "About"))
            ?? throw new ToolException(
                $"{Path.Combine(repo.StaticProperties().AssetsDir, "About", PublishedFileIdFile.FileName)} does not exist. Pass --id with the Workshop item's id.");

        using var client = SteamWorkshopClient.Connect();
        var item = client.GetItem(itemId) ?? throw new ToolException($"Could not read Workshop item {itemId}.");
        Console.WriteLine($"Read the description of '{item.Title}' ({SteamWorkshop.ItemUrl(itemId)}).");
        return item.Description;
    }
}
