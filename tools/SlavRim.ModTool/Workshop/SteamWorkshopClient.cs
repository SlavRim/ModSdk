using System.Runtime.InteropServices;
using SlavRim.ModTool.Cli;
using Steamworks;

namespace SlavRim.ModTool.Workshop;

/// <summary>
/// Publishes through the Steamworks API (ISteamUGC) as the user logged in to the running Steam
/// client, the same way RimWorld's in-game uploader does. The account must own RimWorld.
/// </summary>
public sealed class SteamWorkshopClient : IWorkshopClient
{
    private static readonly AppId_t AppId = new(SteamWorkshop.RimWorldAppId);
    private static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(2);
    private bool _disposed;

    private SteamWorkshopClient()
    {
    }

    public static SteamWorkshopClient Connect()
    {
        SteamNative.Register();
        if (!File.Exists(SteamNative.LibraryPath))
        {
            throw new ToolException($"The Steam API library is missing: {SteamNative.LibraryPath}. Reinstall SlavRim.ModTool.");
        }

        if (!Packsize.Test())
        {
            throw new ToolException(
                $"The Steamworks.NET build loaded for this platform ({RuntimeInformation.RuntimeIdentifier}) does not match it. " +
                "On Apple Silicon, run the tool with an x64 .NET runtime.");
        }

        // Steam reads the app id from the environment when there is no steam_appid.txt next to the executable.
        Environment.SetEnvironmentVariable("SteamAppId", SteamWorkshop.RimWorldAppId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Environment.SetEnvironmentVariable("SteamGameId", SteamWorkshop.RimWorldAppId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        ESteamAPIInitResult result;
        string message;
        try
        {
            result = SteamAPI.InitEx(out message);
        }
        catch (DllNotFoundException exception)
        {
            throw new ToolException($"Could not load the Steam API library {SteamNative.LibraryPath}: {exception.Message}");
        }

        if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
        {
            var hint = result switch
            {
                ESteamAPIInitResult.k_ESteamAPIInitResult_NoSteamClient => "Start Steam and log in to the account that owns RimWorld.",
                ESteamAPIInitResult.k_ESteamAPIInitResult_VersionMismatch => "Update the Steam client.",
                _ => "Make sure Steam is running and logged in to an account that owns RimWorld.",
            };
            throw new ToolException($"Could not connect to Steam ({result}{(string.IsNullOrWhiteSpace(message) ? string.Empty : $": {message}")}). {hint}");
        }

        if (!SteamApps.BIsSubscribedApp(AppId))
        {
            SteamAPI.Shutdown();
            throw new ToolException("The Steam account that is logged in does not own RimWorld, so it cannot publish RimWorld Workshop items.");
        }

        Console.WriteLine($"Connected to Steam as {SteamFriends.GetPersonaName()}.");
        return new SteamWorkshopClient();
    }

    public (ulong PublishedFileId, bool NeedsLegalAgreement) CreateItem()
    {
        var call = SteamUGC.CreateItem(AppId, EWorkshopFileType.k_EWorkshopFileTypeCommunity);
        var result = Await<CreateItemResult_t>(call, "create the Workshop item", CallTimeout, onPump: null);
        EnsureOk(result.m_eResult, "create the Workshop item");
        return (result.m_nPublishedFileId.m_PublishedFileId, result.m_bUserNeedsToAcceptWorkshopLegalAgreement);
    }

    public WorkshopResult SubmitUpdate(WorkshopUpdate update, IProgress<WorkshopProgress> progress)
    {
        var handle = SteamUGC.StartItemUpdate(AppId, new PublishedFileId_t(update.PublishedFileId));

        if (update.ContentDirectory is not null)
        {
            Require(SteamUGC.SetItemContent(handle, Path.GetFullPath(update.ContentDirectory)), "content folder");
        }

        if (update.PreviewFile is not null)
        {
            Require(SteamUGC.SetItemPreview(handle, Path.GetFullPath(update.PreviewFile)), "preview image");
        }

        if (update.Tags is not null)
        {
            Require(SteamUGC.SetItemTags(handle, update.Tags.ToList()), "tags");
        }

        if (update.Title is not null)
        {
            Require(SteamUGC.SetItemTitle(handle, update.Title), "title");
        }

        if (update.Description is not null)
        {
            Require(SteamUGC.SetItemDescription(handle, update.Description), "description");
        }

        if (update.Visibility is { } visibility)
        {
            Require(SteamUGC.SetItemVisibility(handle, ToSteam(visibility)), "visibility");
        }

        // A null change note reaches Steam as NULL: no change log entry, so a page edit is not shown as a new version.
        var action = update.IsPageEdit ? "update the Workshop item's page" : "upload the Workshop item";
        var call = SteamUGC.SubmitItemUpdate(handle, update.ChangeNote);
        var lastReport = (Status: EItemUpdateStatus.k_EItemUpdateStatusInvalid, Processed: 0UL);
        var lastChange = DateTime.UtcNow;

        // Uploads can take a long time; there is no overall timeout while Steam reports progress. Preparing the
        // config is quick, though, so Steam sitting there without a change for long means it will not go on.
        var result = Await<SubmitItemUpdateResult_t>(call, action, timeout: null, onPump: () =>
        {
            var status = SteamUGC.GetItemUpdateProgress(handle, out var processed, out var total);
            if (status != lastReport.Status || processed != lastReport.Processed)
            {
                lastReport = (status, processed);
                lastChange = DateTime.UtcNow;
                progress.Report(new WorkshopProgress(Describe(status), processed, total));
            }
            else if (status is EItemUpdateStatus.k_EItemUpdateStatusPreparingConfig or EItemUpdateStatus.k_EItemUpdateStatusInvalid
                     && DateTime.UtcNow - lastChange > CallTimeout)
            {
                throw new ToolException(
                    $"Steam has been preparing to {action} for {CallTimeout.TotalMinutes:0} minutes without going on. " +
                    "Check that Steam is online, that no other upload of this item is running, and try again.");
            }
        });

        EnsureOk(result.m_eResult, action);
        return new WorkshopResult(result.m_bUserNeedsToAcceptWorkshopLegalAgreement);
    }

    public WorkshopItemDetails? GetItem(ulong publishedFileId)
    {
        var query = SteamUGC.CreateQueryUGCDetailsRequest([new PublishedFileId_t(publishedFileId)], 1);
        if (query == UGCQueryHandle_t.Invalid)
        {
            throw new ToolException("Steam refused to look up the Workshop item.");
        }

        try
        {
            SteamUGC.SetReturnLongDescription(query, true);
            var completed = Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "look up the Workshop item", CallTimeout, onPump: null);
            EnsureOk(completed.m_eResult, "look up the Workshop item");
            if (completed.m_unNumResultsReturned == 0 || !SteamUGC.GetQueryUGCResult(query, 0, out var details))
            {
                throw new ToolException($"Steam returned nothing for Workshop item {publishedFileId}. Check About/PublishedFileId.txt.");
            }

            EnsureOk(details.m_eResult, "look up the Workshop item");
            var tags = details.m_rgchTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return new WorkshopItemDetails(details.m_rgchTitle, details.m_rgchDescription, tags, details.m_nPreviewFileSize, FromSteam(details.m_eVisibility));
        }
        finally
        {
            SteamUGC.ReleaseQueryUGCRequest(query);
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            SteamAPI.Shutdown();
        }
    }

    private static T Await<T>(SteamAPICall_t call, string action, TimeSpan? timeout, Action? onPump)
        where T : struct
    {
        if (call == SteamAPICall_t.Invalid)
        {
            throw new ToolException($"Steam refused to {action}.");
        }

        T? received = null;
        var ioFailure = false;
        using var callResult = CallResult<T>.Create((value, failed) =>
        {
            received = value;
            ioFailure = failed;
        });
        callResult.Set(call);

        var deadline = timeout is null ? DateTime.MaxValue : DateTime.UtcNow + timeout.Value;
        while (received is null)
        {
            SteamAPI.RunCallbacks();
            onPump?.Invoke();
            if (DateTime.UtcNow > deadline)
            {
                throw new ToolException($"Timed out waiting for Steam to {action}.");
            }

            Thread.Sleep(100);
        }

        if (ioFailure)
        {
            throw new ToolException($"Steam reported an I/O failure while trying to {action}.");
        }

        return received.Value;
    }

    private static void Require(bool accepted, string what)
    {
        if (!accepted)
        {
            throw new ToolException($"Steam rejected the Workshop item {what}.");
        }
    }

    private static void EnsureOk(EResult result, string action)
    {
        if (result == EResult.k_EResultOK)
        {
            return;
        }

        var hint = result switch
        {
            EResult.k_EResultInsufficientPrivilege => "The account is restricted from uploading Workshop content.",
            EResult.k_EResultBanned => "The account is banned from the Workshop.",
            EResult.k_EResultTimeout => "Steam timed out; try again.",
            EResult.k_EResultNotLoggedOn => "Log in to Steam.",
            EResult.k_EResultServiceUnavailable => "The Workshop is unavailable; try again later.",
            EResult.k_EResultInvalidParam => "A title, description, tag, or path was invalid.",
            EResult.k_EResultAccessDenied => "The account cannot update this item; only its owner can.",
            EResult.k_EResultFileNotFound => "The Workshop item does not exist, or a content or preview path is wrong. Check About/PublishedFileId.txt.",
            EResult.k_EResultLimitExceeded => "The Steam Cloud quota is exceeded, or the preview image is too large.",
            EResult.k_EResultLockingFailed => "Steam could not lock the item; try again.",
            EResult.k_EResultDuplicateRequest => "An upload for this item is already in progress.",
            _ => null,
        };

        throw new ToolException($"Steam could not {action}: {result}.{(hint is null ? string.Empty : " " + hint)}");
    }

    private static ERemoteStoragePublishedFileVisibility ToSteam(WorkshopVisibility visibility) => visibility switch
    {
        WorkshopVisibility.Public => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic,
        WorkshopVisibility.FriendsOnly => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly,
        WorkshopVisibility.Private => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate,
        WorkshopVisibility.Unlisted => ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted,
        _ => throw new ArgumentOutOfRangeException(nameof(visibility)),
    };

    private static WorkshopVisibility? FromSteam(ERemoteStoragePublishedFileVisibility visibility) => visibility switch
    {
        ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic => WorkshopVisibility.Public,
        ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityFriendsOnly => WorkshopVisibility.FriendsOnly,
        ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate => WorkshopVisibility.Private,
        ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted => WorkshopVisibility.Unlisted,
        _ => null,
    };

    private static string Describe(EItemUpdateStatus status) => status switch
    {
        EItemUpdateStatus.k_EItemUpdateStatusPreparingConfig => "preparing",
        EItemUpdateStatus.k_EItemUpdateStatusPreparingContent => "preparing content",
        EItemUpdateStatus.k_EItemUpdateStatusUploadingContent => "uploading content",
        EItemUpdateStatus.k_EItemUpdateStatusUploadingPreviewFile => "uploading preview",
        EItemUpdateStatus.k_EItemUpdateStatusCommittingChanges => "committing",
        _ => "waiting",
    };
}
