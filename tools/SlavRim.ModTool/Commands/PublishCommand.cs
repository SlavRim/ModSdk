using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;
using SlavRim.ModTool.Packaging;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Commands;

public static class PublishCommand
{
    private static readonly Option<string?> ChangeNote = new("--change-note")
    {
        Description = "The change note shown on the Workshop item's change log.",
        HelpName = "TEXT",
    };

    private static readonly Option<FileInfo?> ChangeNoteFile = new("--change-note-file")
    {
        Description = "Read the change note from a file (for example a release notes section).",
        HelpName = "FILE",
    };

    private static readonly Option<bool> CreateItem = new("--create")
    {
        Description = "Create a new Workshop item when About/PublishedFileId.txt does not exist, and save its id there.",
    };

    private static readonly Option<bool> SyncMetadata = new("--sync-metadata")
    {
        Description = "Also overwrite the item's title and description with About.xml's <name> and the description (README.md's DESCRIPTION section as Steam BBCode, or About.xml's <description>). New items always get them.",
    };

    private static readonly Option<bool> SyncPreview = new("--sync-preview")
    {
        Description = "Also replace the item's preview image with About/Preview.gif or About/Preview.png. New items always get it when the file exists.",
    };

    private static readonly Option<bool> Sync = new("--sync")
    {
        Description = "Ask whether to also sync the item's title and description and its preview image, for each not already chosen with --sync-metadata or --sync-preview.",
    };

    private static readonly Option<bool> OnlySync = new("--only-sync", "--sync-only")
    {
        Description = "Update only the existing item's page, without building or uploading the mod: its title, description and tags (--sync-metadata), preview image (--sync-preview) and visibility (--visibility). Without --sync-metadata or --sync-preview it asks about each.",
    };

    private static readonly Option<WorkshopVisibility?> Visibility = new("--visibility")
    {
        Description = "Set the item's visibility. New items default to Private so they can be checked before going public; existing items keep theirs.",
    };

    private static readonly Option<bool> NoBuild = new("--no-build")
    {
        Description = "Publish the existing release build in build/<ModName>/ instead of rebuilding every version.",
    };

    private static readonly Option<bool> NoVerify = new("--no-verify")
    {
        Description = "Skip the verify checks: only build every version in release (unless --no-build) and publish the result.",
    };

    private static readonly Option<bool> DryRun = new("--dry-run")
    {
        Description = "Build, verify (unless --no-verify), and stage the upload, then print what would be sent instead of contacting Steam.",
    };

    private static readonly Option<bool> Force = new("--force")
    {
        Description = "Publish even when the build is not a release version: built from a commit without a vX.Y.Z tag, with no mod version recorded, or game versions built at different mod versions.",
    };

    public static Command Create() =>
        new Command("publish", "Build every game version in release, verify the result (unless --no-verify), and upload it to the mod's Steam Workshop item. Needs the Steam client running and logged in to an account that owns RimWorld.")
            .With(ChangeNote, ChangeNoteFile, CreateItem, SyncMetadata, SyncPreview, Sync, OnlySync, Visibility, NoBuild, NoVerify, DryRun, Force, CommonOptions.AllowExperimental, CommonOptions.Dotnet)
            .WithAction(result =>
            {
                var request = ReadRequest(result) with
                {
                    Build = !result.GetValue(NoBuild),
                    Verify = !result.GetValue(NoVerify),
                    DryRun = result.GetValue(DryRun),
                    Force = result.GetValue(Force),
                    OnlySync = result.GetValue(OnlySync),
                };
                return Run(Prepare(CommonOptions.Repo(result), CommonOptions.DotnetPath(result), request));
            });

    /// <summary>
    /// The file in the mod root that keeps publish from ever updating an existing item's description, for pages
    /// whose description is large and custom-made on Steam. New items still get one.
    /// </summary>
    public const string DescriptionIgnoreFile = "description.ignore";

    /// <summary>The options that say what to upload and how, shared with <c>version --publish</c>.</summary>
    /// <remarks>Not --sync: <c>version</c> always asks what to sync when it can.</remarks>
    internal static readonly Option[] WorkshopOptions = [ChangeNote, ChangeNoteFile, CreateItem, SyncMetadata, SyncPreview, Visibility];

    /// <summary>What to publish and how.</summary>
    public sealed record Request(
        string ChangeNote = "",
        bool Create = false,
        bool SyncMetadata = false,
        bool SyncPreview = false,
        bool AskToSync = false,
        WorkshopVisibility? Visibility = null,
        bool Build = true,
        bool Verify = true,
        bool DryRun = false,
        bool Force = false,
        bool AllowExperimental = false,
        bool OnlySync = false);

    /// <summary>A publish whose inputs have been checked: ready to build, verify, and upload.</summary>
    public sealed record Prepared(
        RepoLayout Repo,
        string Dotnet,
        Request Request,
        ModProperties Properties,
        AboutMetadata About,
        string Description,
        string? Preview,
        ulong? PublishedFileId,
        Func<string, bool> Ask)
    {
        /// <summary>
        /// Whether the item's description is left alone: <see cref="DescriptionIgnoreFile"/> exists and the item is not new.
        /// <see cref="Description"/> is then empty and never sent or checked.
        /// </summary>
        public bool IgnoreDescription { get; init; }

        /// <summary>
        /// Asks what to sync (<see cref="ChooseSync"/>) and returns the settled request with the preview to upload
        /// from About/, or null to keep the item's current one. Run once every check has passed, just before uploading.
        /// </summary>
        internal (Request Request, string? Preview) Settle()
        {
            var request = ChooseSync(Request, Preview, Ask);
            return (request, request.Create || request.SyncPreview ? Preview : null);
        }
    }

    /// <summary>Reads the <see cref="WorkshopOptions"/> and --allow-experimental; the build options keep their defaults.</summary>
    internal static Request ReadRequest(ParseResult result) => new(
        ReadChangeNote(result),
        Create: result.GetValue(CreateItem),
        SyncMetadata: result.GetValue(SyncMetadata),
        SyncPreview: result.GetValue(SyncPreview),
        AskToSync: result.GetResult(Sync) is not null && result.GetValue(Sync),
        Visibility: result.GetValue(Visibility),
        AllowExperimental: result.GetValue(CommonOptions.AllowExperimental));

    /// <summary>
    /// Checks everything that can be checked without building or contacting Steam: generated files in sync,
    /// About.xml metadata within the Workshop's limits, and a Workshop item to update (or --create). Changes nothing
    /// and asks nothing: what --sync asks is asked by <see cref="Run"/> right before uploading.
    /// </summary>
    /// <param name="ask">Asks the --sync questions; defaults to asking on the console.</param>
    public static Prepared Prepare(RepoLayout repo, string dotnet, Request request, Func<string, bool>? ask = null)
    {
        if (request.OnlySync && request.Create)
        {
            throw new ToolException("--only-sync updates an existing Workshop item; publish it with --create first.");
        }

        if (request.OnlySync && request.ChangeNote.Length > 0)
        {
            throw new ToolException("--only-sync only edits the Workshop page and adds no new version to its change log, so it takes no change note.");
        }

        var table = VersionTableStore.Load(repo.VersionsFile);
        table.Validate();

        // Only the uploaded build depends on the generated files.
        if (!request.OnlySync && SyncCommand.Run(repo, check: true) != 0)
        {
            throw new ToolException("Generated version files are out of date. Run rim-mod-tool sync, commit, and publish again.");
        }

        var properties = repo.Properties(dotnet);
        var about = AboutMetadata.Load(Path.Combine(properties.AboutDir, "About.xml"));
        var ignoreDescription = !request.Create && File.Exists(Path.Combine(repo.Root, DescriptionIgnoreFile));
        var description = ignoreDescription ? string.Empty : WorkshopDescription(repo, about);
        var preview = SteamWorkshop.FindPreview(properties.AboutDir);
        var publishedFileId = PublishedFileIdFile.Read(properties.AboutDir);

        if (publishedFileId is null && !request.Create)
        {
            throw new ToolException(
                $"{Path.Combine(properties.AboutDir, PublishedFileIdFile.FileName)} does not exist. " +
                "Pass --create to create a new Workshop item, or add the id of the existing item to that file.");
        }

        if (publishedFileId is not null && request.Create)
        {
            throw new ToolException($"The mod is already published as Workshop item {publishedFileId}; drop --create to update it.");
        }

        // Checked now whenever the preview may be uploaded, so a yes to --sync cannot fail after the build.
        var mayUploadPreview = request.Create || request.SyncPreview || AsksToSync(request);
        ValidateMetadata(about, description, mayUploadPreview ? preview : null);

        return new Prepared(repo, dotnet, request, properties, about, description, preview, publishedFileId,
            ask ?? (question => ReleaseTag.AskOnConsole(question, "Pass --sync-metadata and/or --sync-preview instead of asking.")))
        {
            IgnoreDescription = ignoreDescription,
        };
    }

    /// <summary>
    /// Settles what to sync. New items always get their metadata and preview, so nothing is asked. Otherwise
    /// --sync, or --only-sync with neither --sync-metadata nor --sync-preview, asks about each one not already chosen
    /// (the preview only when <paramref name="preview"/> exists). The result never asks again.
    /// </summary>
    internal static Request ChooseSync(Request request, string? preview, Func<string, bool> ask)
    {
        if (!AsksToSync(request))
        {
            return request with { AskToSync = false };
        }

        var syncMetadata = request.SyncMetadata
            || ask("Sync the Workshop title, description and tags with About.xml and README.md?");
        var syncPreview = request.SyncPreview
            || (preview is not null && ask($"Replace the Workshop preview image with {Path.GetFileName(preview)}?"));
        return request with { SyncMetadata = syncMetadata, SyncPreview = syncPreview, AskToSync = false };
    }

    /// <summary>Whether <see cref="ChooseSync"/> asks anything for <paramref name="request"/>.</summary>
    private static bool AsksToSync(Request request) =>
        !request.Create && (request.AskToSync || (request.OnlySync && !request.SyncMetadata && !request.SyncPreview));

    /// <summary>
    /// Builds, verifies, stages, and uploads a prepared publish. The --sync questions are asked once all of that
    /// has passed, right before the upload.
    /// </summary>
    public static int Run(Prepared prepared)
    {
        var (repo, dotnet, request, properties, about, description, _, publishedFileId, _) = prepared;
        var table = VersionTableStore.Load(repo.VersionsFile);
        var dryRun = request.DryRun;
        var allowExperimental = request.AllowExperimental;

        if (request.OnlySync)
        {
            return RunOnlySync(prepared, table);
        }

        if (!request.Verify)
        {
            if (request.Build)
            {
                BuildForPublish(repo, dotnet, table, allowExperimental);
            }

            Console.WriteLine("Skipping verification (--no-verify).");
        }
        else
        {
            var verifyOptions = new ModVerifier.Options(BuildService.Distribution, Build: request.Build, AllowExperimental: allowExperimental);
            if (!ModVerifier.Verify(repo, dotnet, table.Versions, verifyOptions))
            {
                throw new ToolException("Verification failed; nothing was published.");
            }
        }

        var stageRoot = Path.Combine(Path.GetTempPath(), "slavrim-mod-publish-" + Guid.NewGuid().ToString("N"));
        var stage = Path.Combine(stageRoot, properties.ModName);
        try
        {
            var staged = ModStager.Stage(properties, table, properties.ModOutputDir, stage, version => allowExperimental && version.Experimental);
            var modVersion = CheckReleaseVersion(staged.ModVersions, request.Force);
            Console.WriteLine();
            Console.WriteLine($"Staged {properties.ModName} {modVersion} ({string.Join(", ", staged.Included)}) for upload.");

            string? preview;
            (request, preview) = prepared.Settle();

            using IWorkshopClient client = dryRun ? new DryRunWorkshopClient() : SteamWorkshopClient.Connect();

            var needsAgreement = false;
            if (publishedFileId is null)
            {
                var (createdId, agreement) = client.CreateItem();
                needsAgreement |= agreement;
                publishedFileId = createdId;

                if (!dryRun)
                {
                    // Saved before uploading, so a failed upload is retried as an update of this item, not a duplicate.
                    PublishedFileIdFile.Write(properties.AboutDir, createdId);
                    PublishedFileIdFile.Write(Path.Combine(stage, "About"), createdId);
                    Console.WriteLine($"Created Workshop item {createdId}; saved its id to {Path.Combine(properties.AboutDir, PublishedFileIdFile.FileName)}. Commit that file.");
                }
            }

            var isNew = request.Create;
            var syncMetadata = isNew || request.SyncMetadata;
            var update = new WorkshopUpdate(
                publishedFileId.Value,
                stage,
                preview is not null ? Path.Combine(stage, "About", Path.GetFileName(preview)) : null,
                Tags(about, table),
                request.ChangeNote,
                syncMetadata ? about.Name : null,
                syncMetadata && !prepared.IgnoreDescription ? description : null,
                request.Visibility ?? (isNew ? WorkshopVisibility.Private : null));

            var outcome = client.SubmitUpdate(update, new Progress());
            needsAgreement |= outcome.NeedsLegalAgreement;
            Console.WriteLine();

            if (dryRun)
            {
                Console.WriteLine("Dry run: nothing was sent to Steam.");
                return 0;
            }

            Console.WriteLine($"Published {properties.ModName} to {SteamWorkshop.ItemUrl(publishedFileId.Value)}");
            if (isNew && update.Visibility == WorkshopVisibility.Private)
            {
                Console.WriteLine("The new item is private. Check it on Steam, then make it public there or with: rim-mod-tool publish --visibility Public");
            }

            if (needsAgreement)
            {
                Console.WriteLine($"warning: accept the Steam Workshop legal agreement ({SteamWorkshop.LegalAgreementUrl}) or the item stays hidden.");
            }

            return 0;
        }
        finally
        {
            if (Directory.Exists(stageRoot))
            {
                Directory.Delete(stageRoot, recursive: true);
            }
        }
    }

    /// <summary>
    /// --only-sync: updates the item's page (metadata, preview, visibility) and leaves its content as it is. Only what
    /// differs from the item on Steam is sent; Steam does not finish an update that changes nothing.
    /// </summary>
    private static int RunOnlySync(Prepared prepared, VersionTable table)
    {
        var (request, preview) = prepared.Settle();
        if (prepared.IgnoreDescription && request.SyncMetadata)
        {
            Console.WriteLine($"Leaving the Workshop description as it is ({DescriptionIgnoreFile}).");
        }

        var (_, _, _, properties, about, description, _, publishedFileId, _) = prepared;
        var id = publishedFileId!.Value;

        // Steam uploads the preview from where it is; the mod content is left out entirely.
        var update = new WorkshopUpdate(
            id,
            ContentDirectory: null,
            preview,
            request.SyncMetadata ? Tags(about, table) : null,
            ChangeNote: null,
            request.SyncMetadata ? about.Name : null,
            request.SyncMetadata && !prepared.IgnoreDescription ? description : null,
            request.Visibility);

        if (!HasPageChanges(update))
        {
            Console.WriteLine("Nothing to sync: the Workshop item was left as it is.");
            return 0;
        }

        using IWorkshopClient client = request.DryRun ? new DryRunWorkshopClient() : SteamWorkshopClient.Connect();
        if (client.GetItem(id) is { } current)
        {
            update = WithoutUnchanged(update, current);
            if (!HasPageChanges(update))
            {
                Console.WriteLine($"The Workshop item already matches: nothing to sync at {SteamWorkshop.ItemUrl(id)}.");
                return 0;
            }
        }

        var outcome = client.SubmitUpdate(update, new Progress());
        Console.WriteLine();

        if (request.DryRun)
        {
            Console.WriteLine("Dry run: nothing was sent to Steam.");
            return 0;
        }

        var synced = new[]
        {
            update.Title is not null ? "title" : null,
            update.Description is not null ? "description" : null,
            update.Tags is not null ? "tags" : null,
            update.PreviewFile is not null ? "preview image" : null,
            update.Visibility is { } visibility ? $"visibility ({visibility})" : null,
        }.OfType<string>();
        Console.WriteLine($"Synced the {string.Join(", ", synced)} of {properties.ModName} at {SteamWorkshop.ItemUrl(id)} without uploading the mod.");

        if (outcome.NeedsLegalAgreement)
        {
            Console.WriteLine($"warning: accept the Steam Workshop legal agreement ({SteamWorkshop.LegalAgreementUrl}) or the item stays hidden.");
        }

        return 0;
    }

    private static bool HasPageChanges(WorkshopUpdate update) =>
        update.Title is not null || update.Description is not null || update.Tags is not null
        || update.PreviewFile is not null || update.Visibility is not null;

    /// <summary>
    /// <paramref name="update"/> without the fields <paramref name="current"/> already has. The preview counts as the
    /// same when its size matches, since Steam only reports the size of the image it has.
    /// </summary>
    internal static WorkshopUpdate WithoutUnchanged(WorkshopUpdate update, WorkshopItemDetails current)
    {
        static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

        var sameTags = update.Tags is not null
            && update.Tags.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(current.Tags);
        var samePreview = update.PreviewFile is not null && new FileInfo(update.PreviewFile).Length == current.PreviewFileSize;

        return update with
        {
            Title = update.Title is not null && update.Title.Trim() == current.Title.Trim() ? null : update.Title,
            Description = update.Description is not null && Normalize(update.Description) == Normalize(current.Description) ? null : update.Description,
            Tags = sameTags ? null : update.Tags,
            PreviewFile = samePreview ? null : update.PreviewFile,
            Visibility = update.Visibility == current.Visibility ? null : update.Visibility,
        };
    }

    /// <summary>
    /// Builds every version with the distribution settings, as verify would, without checking the output.
    /// With --allow-experimental, a failed experimental version is left out of the upload instead of stopping it.
    /// </summary>
    private static void BuildForPublish(RepoLayout repo, string dotnet, VersionTable table, bool allowExperimental)
    {
        foreach (var version in table.Versions)
        {
            try
            {
                BuildService.Build(repo, version, dotnet, BuildService.Distribution);
            }
            catch (ToolException exception) when (allowExperimental && version.Experimental)
            {
                Console.Error.WriteLine($"warning: {exception.Message} Ignored because {version.Version} is experimental.");
            }
        }
    }

    /// <summary>
    /// The mod version being published. Fails unless every staged game version was built at the same
    /// release version (X.Y.Z, from a vX.Y.Z tag on the built commit); with <paramref name="force"/> it warns instead.
    /// </summary>
    internal static string CheckReleaseVersion(IReadOnlyDictionary<string, string?> modVersions, bool force)
    {
        var problem = UnversionedReason(modVersions);
        if (problem is null)
        {
            return modVersions.Values.First()!;
        }

        if (!force)
        {
            throw new ToolException($"{problem} Tag the commit with vX.Y.Z and publish again, or pass --force to publish it anyway.");
        }

        Console.Error.WriteLine($"warning: {problem} Publishing anyway (--force).");
        var distinct = modVersions.Values.Distinct().ToArray();
        return distinct.Length == 1 && !string.IsNullOrEmpty(distinct[0]) ? distinct[0]! : "(unversioned)";
    }

    /// <summary>Why the built game versions are not one release version, or null when they are.</summary>
    internal static string? UnversionedReason(IReadOnlyDictionary<string, string?> modVersions)
    {
        if (modVersions.Count == 0)
        {
            return "No game version was built.";
        }

        var unrecorded = modVersions.Where(pair => string.IsNullOrEmpty(pair.Value)).Select(pair => pair.Key).ToArray();
        if (unrecorded.Length > 0)
        {
            return $"build-info.json records no mod version for game {string.Join(", ", unrecorded)} (built with an SDK older than tag versioning?).";
        }

        var distinct = modVersions.Values.Distinct(StringComparer.Ordinal).ToArray();
        if (distinct.Length > 1)
        {
            return $"The game versions were built at different mod versions ({string.Join(", ", modVersions.Select(pair => $"{pair.Key}: {pair.Value}"))}). Rebuild them all.";
        }

        var version = distinct[0]!;
        return ReleaseVersion.IsMatch(version)
            ? null
            : $"Mod version {version} is not a release: the built commit has no vX.Y.Z tag.";
    }

    private static readonly System.Text.RegularExpressions.Regex ReleaseVersion = new(@"^\d+\.\d+\.\d+$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>RimWorld's Workshop browser filters on the "Mod" tag and one tag per supported game version.</summary>
    internal static IReadOnlyList<string> Tags(AboutMetadata about, VersionTable table) =>
        new[] { "Mod" }
            .Concat(about.SupportedVersions.Count > 0 ? about.SupportedVersions : table.Versions.Select(version => version.Version))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string ReadChangeNote(ParseResult result)
    {
        var text = result.GetValue(ChangeNote);
        var file = result.GetValue(ChangeNoteFile);
        if (text is not null && file is not null)
        {
            throw new ToolException("Pass either --change-note or --change-note-file, not both.");
        }

        if (file is not null)
        {
            if (!file.Exists)
            {
                throw new ToolException($"Change note file not found: {file.FullName}");
            }

            text = File.ReadAllText(file.FullName);
        }

        return text?.Trim().Replace("\r\n", "\n", StringComparison.Ordinal) ?? string.Empty;
    }

    /// <summary>
    /// The Workshop description: README.md's DESCRIPTION section converted to Steam BBCode when the README
    /// has one, otherwise About.xml's description as written.
    /// </summary>
    internal static string WorkshopDescription(RepoLayout repo, AboutMetadata about)
    {
        var markdown = File.Exists(repo.ReadmeFile) ? ReadmeDescription.Extract(File.ReadAllText(repo.ReadmeFile)) : null;
        if (markdown is null)
        {
            return about.Description;
        }

        var description = ReadmeDescription.ToSteam(markdown, out var warnings);
        foreach (var warning in warnings)
        {
            Console.Error.WriteLine($"warning: README.md description: {warning}.");
        }

        return description;
    }

    private static void ValidateMetadata(AboutMetadata about, string description, string? preview)
    {
        if (about.Name.Length > SteamWorkshop.MaxTitleLength)
        {
            throw new ToolException($"About.xml <name> is {about.Name.Length} characters; the Workshop allows {SteamWorkshop.MaxTitleLength}.");
        }

        if (description.Length > SteamWorkshop.MaxDescriptionLength)
        {
            throw new ToolException($"The Workshop description is {description.Length} characters; the Workshop allows {SteamWorkshop.MaxDescriptionLength}.");
        }

        if (preview is null)
        {
            return;
        }

        var size = new FileInfo(preview).Length;
        if (size > SteamWorkshop.MaxPreviewBytes)
        {
            throw new ToolException($"{preview} is {size:N0} bytes; Steam accepts preview images up to {SteamWorkshop.MaxPreviewBytes:N0} bytes.");
        }
    }

    private sealed class Progress : IProgress<WorkshopProgress>
    {
        public void Report(WorkshopProgress value)
        {
            var amount = value.BytesTotal > 0
                ? $" {value.BytesProcessed * 100 / value.BytesTotal}% ({value.BytesProcessed:N0} / {value.BytesTotal:N0} bytes)"
                : string.Empty;
            Console.WriteLine($"  {value.Status}{amount}");
        }
    }
}
