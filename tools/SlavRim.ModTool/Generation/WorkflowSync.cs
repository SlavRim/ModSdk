using System.Net.Http;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// Keeps a mod's ExampleMod workflows (<c>sdk-update.yml</c> and <c>build.yml</c> under
/// <c>.github/workflows/</c>) in step with the ones in the ExampleMod repository. Only a workflow the
/// mod already has is updated: they are opt-in, never added.
/// </summary>
/// <remarks>
/// A file named after a workflow in the mod's root keeps that workflow as it is:
/// <c>sdk-update.ignore</c> for <c>sdk-update.yml</c>, <c>build.ignore</c> for <c>build.yml</c>.
/// </remarks>
public static class WorkflowSync
{
    public const string WorkflowsDir = ".github/workflows";

    public const string SdkUpdate = "sdk-update.yml";

    public const string Build = "build.yml";

    /// <summary>The workflows synced, by file name.</summary>
    public static readonly IReadOnlyList<string> Workflows = [SdkUpdate, Build];

    /// <summary>ExampleMod's default branch, which the workflows come from.</summary>
    public const string SourceBaseUrl = "https://raw.githubusercontent.com/SlavRim/ExampleMod/HEAD/";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public static string RelativePath(string workflow) => $"{WorkflowsDir}/{workflow}";

    public static string PathIn(RepoLayout repo, string workflow) =>
        Path.Combine(repo.Root, ".github", "workflows", workflow);

    public static string SourceUrl(string workflow) => SourceBaseUrl + RelativePath(workflow);

    /// <summary>Downloads a workflow, by file name, from ExampleMod.</summary>
    public static string Download(string workflow)
    {
        var url = SourceUrl(workflow);
        try
        {
            return Http.GetStringAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            throw new ToolException($"Could not download {url}: {exception.Message}");
        }
    }

    /// <summary>
    /// Writes each workflow from <paramref name="download"/> (given its file name) over the mod's copy,
    /// for the workflows the mod has and does not ignore. A failed download, or content that is not the
    /// workflow asked for, is reported as a warning and leaves the file as it is, so sync still works offline.
    /// </summary>
    public static void Sync(RepoLayout repo, GeneratedFileWriter writer, Func<string, string> download)
    {
        var workflows = Workflows
            .Where(workflow => File.Exists(PathIn(repo, workflow)) && !IsIgnored(repo, workflow))
            .ToList();
        if (workflows.Count == 0)
        {
            return;
        }

        // In CI the sdk-update job commits what sync changed. A job from before workflow syncing cannot
        // drop workflow changes from its commit when its token may not push them, so its update would
        // fail on every release: leave the workflows for a local sync to replace.
        var sdkUpdate = PathIn(repo, SdkUpdate);
        if (IsGitHubActions() && File.Exists(sdkUpdate) && !HandlesWorkflowUpdates(File.ReadAllText(sdkUpdate)))
        {
            Console.Error.WriteLine(
                $"warning: {RelativePath(SdkUpdate)} predates workflow syncing, so workflows are not updated in GitHub Actions. Run rim-mod-tool sync locally once and commit the result.");
            return;
        }

        foreach (var workflow in workflows)
        {
            string content;
            try
            {
                content = download(workflow);
            }
            catch (ToolException exception)
            {
                Console.Error.WriteLine($"warning: {RelativePath(workflow)} was not updated. {exception.Message}");
                continue;
            }

            if (!LooksLikeWorkflow(content, Path.GetFileNameWithoutExtension(workflow)))
            {
                Console.Error.WriteLine($"warning: {RelativePath(workflow)} was not updated: the downloaded file is not that workflow.");
                continue;
            }

            writer.Write(PathIn(repo, workflow), content);
        }
    }

    /// <summary>The file, in the mod's root, that keeps a workflow as it is: <c>sdk-update.ignore</c>, <c>build.ignore</c>.</summary>
    public static string IgnoreFileName(string workflow) => $"{Path.GetFileNameWithoutExtension(workflow)}.ignore";

    internal static bool IsIgnored(RepoLayout repo, string workflow) =>
        File.Exists(Path.Combine(repo.Root, IgnoreFileName(workflow)));

    /// <summary>Marks an sdk-update workflow whose update job copes with a token that may not push workflow changes.</summary>
    internal const string SyncAwareMarker = "workflow_changed=";

    internal static bool HandlesWorkflowUpdates(string workflow) =>
        workflow.Contains(SyncAwareMarker, StringComparison.Ordinal);

    private static bool IsGitHubActions() =>
        string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="content"/> is a workflow with the top-level <c>name: </c><paramref name="name"/>.</summary>
    internal static bool LooksLikeWorkflow(string content, string name) =>
        XmlIo.Normalize(content).Split('\n').Any(line => line.TrimEnd() == $"name: {name}")
        && content.Contains("jobs:", StringComparison.Ordinal);
}
