using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Workshop;

namespace SlavRim.ModTool.Tests;

public class WorkshopTests
{
    [Fact]
    public void About_ReadsNameDescriptionAndVersions()
    {
        using var mod = new TestMod("1.6", "1.7");
        var about = mod.Write(
            "Assets/About/About.xml",
            """
            <ModMetaData>
              <name> My Mod </name>
              <supportedVersions><li>1.6</li><li>1.7</li></supportedVersions>
              <description><![CDATA[Line one
            [b]Line two[/b]]]></description>
            </ModMetaData>
            """);

        var metadata = AboutMetadata.Load(about);

        Assert.Equal("My Mod", metadata.Name);
        Assert.Equal("Line one\n[b]Line two[/b]", metadata.Description.Replace("\r\n", "\n"));
        Assert.Equal(["Mod", "1.6", "1.7"], PublishCommand.Tags(metadata, mod.Table));
    }

    [Fact]
    public void About_RequiresAName()
    {
        using var mod = new TestMod("1.7");
        var about = mod.Write("Assets/About/About.xml", "<ModMetaData><description>x</description></ModMetaData>");

        Assert.Throws<ToolException>(() => AboutMetadata.Load(about));
    }

    [Fact]
    public void PublishedFileId_RoundTrips()
    {
        using var mod = new TestMod("1.7");
        var about = mod.PathOf("Assets", "About");

        Assert.Null(PublishedFileIdFile.Read(about));
        PublishedFileIdFile.Write(about, 3_141_592_653UL);
        Assert.Equal(3_141_592_653UL, PublishedFileIdFile.Read(about));
    }

    [Fact]
    public void Preview_IsOptionalAndPrefersGif()
    {
        using var mod = new TestMod("1.7");
        var about = mod.PathOf("Assets", "About");

        Assert.Null(SteamWorkshop.FindPreview(about));

        mod.Write("Assets/About/Preview.png", "png");
        Assert.Equal(Path.Combine(about, "Preview.png"), SteamWorkshop.FindPreview(about));

        mod.Write("Assets/About/Preview.gif", "gif");
        Assert.Equal(Path.Combine(about, "Preview.gif"), SteamWorkshop.FindPreview(about));
    }

    [Fact]
    public void PublishedFileId_RejectsGarbage()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/About/PublishedFileId.txt", "not a number");

        Assert.Throws<ToolException>(() => PublishedFileIdFile.Read(mod.PathOf("Assets", "About")));
    }

    [Fact]
    public void SteamNative_ShipsALibraryForThisPlatform()
    {
        Assert.True(File.Exists(SteamNative.LibraryPath), $"Missing {SteamNative.LibraryPath}");
    }

    [Fact]
    public void ReleaseVersion_AcceptsOneTaggedVersion()
    {
        var versions = new Dictionary<string, string?> { ["1.6"] = "1.2.0", ["1.7"] = "1.2.0" };

        Assert.Null(PublishCommand.UnversionedReason(versions));
        Assert.Equal("1.2.0", PublishCommand.CheckReleaseVersion(versions, force: false));
    }

    [Theory]
    [InlineData("1.2.1-dev.3", "not a release")]
    [InlineData("0.0.0-dev", "not a release")]
    [InlineData(null, "no mod version")]
    public void ReleaseVersion_RefusesUnversionedBuildsUnlessForced(string? version, string reason)
    {
        var versions = new Dictionary<string, string?> { ["1.7"] = version };

        Assert.Contains(reason, PublishCommand.UnversionedReason(versions));
        var exception = Assert.Throws<ToolException>(() => PublishCommand.CheckReleaseVersion(versions, force: false));
        Assert.Contains("--force", exception.Message);
        Assert.NotNull(PublishCommand.CheckReleaseVersion(versions, force: true));
    }

    [Fact]
    public void ReleaseVersion_RefusesMixedVersions()
    {
        var versions = new Dictionary<string, string?> { ["1.6"] = "1.1.0", ["1.7"] = "1.2.0" };

        Assert.Contains("different mod versions", PublishCommand.UnversionedReason(versions));
        Assert.Equal("(unversioned)", PublishCommand.CheckReleaseVersion(versions, force: true));
    }

    private static Func<string, bool> Answer(bool answer, List<string> asked) => question =>
    {
        asked.Add(question);
        return answer;
    };

    [Fact]
    public void ChooseSync_AsksNothingWithoutSyncOrOnlySync()
    {
        var asked = new List<string>();
        var request = PublishCommand.ChooseSync(new PublishCommand.Request(SyncPreview: true), "Preview.png", Answer(true, asked));

        Assert.Empty(asked);
        Assert.False(request.SyncMetadata);
        Assert.True(request.SyncPreview);
    }

    [Fact]
    public void ChooseSync_SyncAsksAboutEachNotChosen()
    {
        var asked = new List<string>();
        var request = PublishCommand.ChooseSync(new PublishCommand.Request(AskToSync: true, SyncMetadata: true), "About/Preview.gif", Answer(true, asked));

        Assert.Equal(["Replace the Workshop preview image with Preview.gif?"], asked);
        Assert.True(request.SyncMetadata);
        Assert.True(request.SyncPreview);
        Assert.False(request.AskToSync);
    }

    [Fact]
    public void ChooseSync_SkipsThePreviewQuestionWithoutAPreview()
    {
        var asked = new List<string>();
        var request = PublishCommand.ChooseSync(new PublishCommand.Request(AskToSync: true), preview: null, Answer(false, asked));

        Assert.Single(asked);
        Assert.False(request.SyncMetadata);
        Assert.False(request.SyncPreview);
    }

    [Fact]
    public void ChooseSync_OnlySyncAsksUnlessAFlagSaysWhat()
    {
        var asked = new List<string>();
        var request = PublishCommand.ChooseSync(new PublishCommand.Request(OnlySync: true), "Preview.png", Answer(true, asked));
        Assert.Equal(2, asked.Count);
        Assert.True(request.SyncMetadata && request.SyncPreview);

        asked.Clear();
        request = PublishCommand.ChooseSync(new PublishCommand.Request(OnlySync: true, SyncPreview: true), "Preview.png", Answer(true, asked));
        Assert.Empty(asked);
        Assert.False(request.SyncMetadata);
        Assert.True(request.SyncPreview);
    }

    [Fact]
    public void ChooseSync_NewItemsAreNotAsked()
    {
        var asked = new List<string>();
        PublishCommand.ChooseSync(new PublishCommand.Request(Create: true, AskToSync: true), "Preview.png", Answer(true, asked));

        Assert.Empty(asked);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Settle_AsksThenKeepsThePreviewOnlyWhenSynced(bool answer, bool uploadsPreview)
    {
        var asked = new List<string>();
        var prepared = new PublishCommand.Prepared(
            null!, "dotnet", new PublishCommand.Request(AskToSync: true), null!,
            new AboutMetadata("Mod", "", []), "", "About/Preview.png", 1, Answer(answer, asked));

        var (request, preview) = prepared.Settle();

        Assert.Equal(2, asked.Count);
        Assert.Equal(answer, request.SyncMetadata);
        Assert.Equal(uploadsPreview ? "About/Preview.png" : null, preview);
    }

    [Fact]
    public void WithoutUnchanged_DropsWhatTheItemAlreadyHas()
    {
        var preview = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(preview, new byte[10]);
            var update = new WorkshopUpdate(1, null, preview, ["Mod", "1.6"], "", "Title", "Line 1\nLine 2", WorkshopVisibility.Public);
            var current = new WorkshopItemDetails("Title", "Line 1\r\nLine 2\r\n", ["1.6", "mod"], 10, WorkshopVisibility.Public);

            var result = PublishCommand.WithoutUnchanged(update, current);

            Assert.Null(result.Title);
            Assert.Null(result.Description);
            Assert.Null(result.Tags);
            Assert.Null(result.PreviewFile);
            Assert.Null(result.Visibility);
        }
        finally
        {
            File.Delete(preview);
        }
    }

    [Fact]
    public void WithoutUnchanged_KeepsWhatDiffers()
    {
        var update = new WorkshopUpdate(1, null, null, ["Mod", "1.7"], "", "New title", "New", WorkshopVisibility.Public);
        var current = new WorkshopItemDetails("Old title", "Old", ["Mod", "1.6"], 0, WorkshopVisibility.Private);

        Assert.Equal(update, PublishCommand.WithoutUnchanged(update, current));
    }

    [Fact]
    public void DryRun_ShowsContentAndTagsUnchangedForOnlySync()
    {
        using var client = new DryRunWorkshopClient();
        var output = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(output);
        try
        {
            client.SubmitUpdate(new WorkshopUpdate(42, null, null, null, null, "Title", null, null), new Progress<WorkshopProgress>());
        }
        finally
        {
            Console.SetOut(previous);
        }

        Assert.Contains("content:     (unchanged)", output.ToString());
        Assert.Contains("tags:        (unchanged)", output.ToString());
        Assert.Contains("title:       Title", output.ToString());
        Assert.Contains("Would update the page of Workshop item 42", output.ToString());
        Assert.Contains("change note: (no change log entry)", output.ToString());
    }
}
