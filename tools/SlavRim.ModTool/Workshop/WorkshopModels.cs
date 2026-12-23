using System.Xml.Linq;
using SlavRim.ModTool.Cli;

namespace SlavRim.ModTool.Workshop;

public enum WorkshopVisibility
{
    Public,
    FriendsOnly,
    Private,
    Unlisted,
}

/// <summary>One Workshop item update. Null fields are left unchanged on Steam, the content included.</summary>
public sealed record WorkshopUpdate(
    ulong PublishedFileId,
    string? ContentDirectory,
    string? PreviewFile,
    IReadOnlyList<string>? Tags,
    string ChangeNote,
    string? Title,
    string? Description,
    WorkshopVisibility? Visibility);

public sealed record WorkshopResult(bool NeedsLegalAgreement);

/// <summary>The Steam Workshop operations publish needs. Implementations block until Steam answers.</summary>
public interface IWorkshopClient : IDisposable
{
    /// <summary>Creates an empty Workshop item owned by the logged-in Steam user and returns its id.</summary>
    (ulong PublishedFileId, bool NeedsLegalAgreement) CreateItem();

    WorkshopResult SubmitUpdate(WorkshopUpdate update, IProgress<WorkshopProgress> progress);
}

public sealed record WorkshopProgress(string Status, ulong BytesProcessed, ulong BytesTotal);

public static class SteamWorkshop
{
    public const uint RimWorldAppId = 294100;

    // Steamworks limits: k_cchPublishedDocumentTitleMax, k_cchPublishedDocumentDescriptionMax, and the preview image size.
    public const int MaxTitleLength = 128;
    public const int MaxDescriptionLength = 8000;
    public const long MaxPreviewBytes = 1024 * 1024;

    /// <summary>Preview image names in About/, in order of preference. RimWorld itself shows only Preview.png in game;
    /// the Workshop also accepts a GIF, so a Preview.gif next to it is uploaded instead.</summary>
    public static readonly IReadOnlyList<string> PreviewFileNames = ["Preview.gif", "Preview.png"];

    /// <summary>The preview image to upload from <paramref name="aboutDir"/>, or null when there is none.</summary>
    public static string? FindPreview(string aboutDir) =>
        PreviewFileNames.Select(name => Path.Combine(aboutDir, name)).FirstOrDefault(File.Exists);

    public static string ItemUrl(ulong id) => $"https://steamcommunity.com/sharedfiles/filedetails/?id={id}";

    public const string LegalAgreementUrl = "https://steamcommunity.com/sharedfiles/workshoplegalagreement";
}

/// <summary>The parts of About/About.xml that describe the mod on the Workshop.</summary>
public sealed record AboutMetadata(string Name, string Description, IReadOnlyList<string> SupportedVersions)
{
    public static AboutMetadata Load(string aboutFile)
    {
        if (!File.Exists(aboutFile))
        {
            throw new ToolException($"Missing {aboutFile}.");
        }

        var root = XDocument.Load(aboutFile).Root
            ?? throw new ToolException($"{aboutFile} has no root element.");

        var name = root.Element("name")?.Value.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new ToolException($"{aboutFile} has no <name>; it is the Workshop item title.");
        }

        var description = root.Element("description")?.Value.Trim() ?? string.Empty;
        var versions = root.Element("supportedVersions")?.Elements("li").Select(element => element.Value.Trim()).ToArray() ?? [];
        return new AboutMetadata(name, description, versions);
    }
}

/// <summary>About/PublishedFileId.txt, where RimWorld keeps a mod's Workshop item id.</summary>
public static class PublishedFileIdFile
{
    public const string FileName = "PublishedFileId.txt";

    public static ulong? Read(string aboutDirectory)
    {
        var path = Path.Combine(aboutDirectory, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        var text = File.ReadAllText(path).Trim();
        return ulong.TryParse(text, out var id) && id != 0
            ? id
            : throw new ToolException($"{path} does not contain a Workshop item id: '{text}'.");
    }

    public static void Write(string aboutDirectory, ulong id)
    {
        Directory.CreateDirectory(aboutDirectory);
        File.WriteAllText(Path.Combine(aboutDirectory, FileName), id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
