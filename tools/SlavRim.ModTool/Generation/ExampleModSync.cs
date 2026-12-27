using System.Net.Http;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// Keeps the files a mod copied from ExampleMod in step with the ones in the ExampleMod repository:
/// the workflows <c>sdk-update.yml</c> and <c>build.yml</c> under <c>.github/workflows/</c>, and
/// <c>AGENTS.md</c> (with ExampleMod's names replaced by the mod's), and the code style in
/// <c>.editorconfig</c>. Only a file the mod already has is updated: they are opt-in, never added.
/// </summary>
/// <remarks>
/// A file named after a synced file in the mod's root keeps that file as it is:
/// <c>sdk-update.ignore</c> for <c>sdk-update.yml</c>, <c>build.ignore</c> for <c>build.yml</c>,
/// <c>AGENTS.ignore</c> for <c>AGENTS.md</c>, <c>editorconfig.ignore</c> for <c>.editorconfig</c>.
/// ExampleMod itself (a mod named <c>ExampleMod</c>) is the
/// source of these files, so sync leaves them alone there: its local changes are never overwritten.
/// </remarks>
public static class ExampleModSync
{
    public const string WorkflowsDir = ".github/workflows";

    public const string SdkUpdate = "sdk-update.yml";

    public const string Build = "build.yml";

    public const string Agents = "AGENTS.md";

    public const string EditorConfig = ".editorconfig";

    /// <summary>The workflows synced, by file name.</summary>
    public static readonly IReadOnlyList<string> Workflows = [SdkUpdate, Build];

    /// <summary>Every file synced, by file name.</summary>
    public static readonly IReadOnlyList<string> Files = [.. Workflows, Agents, EditorConfig];

    /// <summary>
    /// The tool that applies the <c>.editorconfig</c> wrapping and alignment rules <c>dotnet format</c> cannot
    /// (<c>dotnet jb cleanupcode</c>), as ExampleMod's tool manifest has it.
    /// </summary>
    public const string FormatToolId = "JetBrains.ReSharper.GlobalTools";

    public const string FormatToolCommand = "jb";

    /// <summary>ExampleMod's default branch, which the files come from.</summary>
    public const string SourceBaseUrl = "https://raw.githubusercontent.com/SlavRim/ExampleMod/HEAD/";

    /// <summary>The name ExampleMod's files use for the mod, its project, solution and build folder.</summary>
    internal const string ExampleModName = "ExampleMod";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public static bool IsWorkflow(string file) => Workflows.Contains(file);

    /// <summary>The file's path relative to the mod's root, with forward slashes.</summary>
    public static string RelativePath(string file) => IsWorkflow(file) ? $"{WorkflowsDir}/{file}" : file;

    public static string PathIn(RepoLayout repo, string file) =>
        Path.Combine([repo.Root, .. RelativePath(file).Split('/')]);

    public static string SourceUrl(string file) => SourceBaseUrl + RelativePath(file);

    /// <summary>The name the ignore command takes for a file: <c>sdk-update</c>, <c>build</c>, <c>AGENTS</c>, <c>editorconfig</c>.</summary>
    public static string ShortName(string file) => Path.GetFileNameWithoutExtension(file.TrimStart('.'));

    /// <summary>Downloads a file, by file name, from ExampleMod.</summary>
    public static string Download(string file)
    {
        var url = SourceUrl(file);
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
    /// Writes each file from <paramref name="download"/> (given its file name) over the mod's copy, for
    /// the files the mod has and does not ignore. A failed download, or content that is not the file
    /// asked for, is reported as a warning and leaves the file as it is, so sync still works offline.
    /// </summary>
    public static void Sync(RepoLayout repo, GeneratedFileWriter writer, Func<string, string> download)
    {
        // ExampleMod is where these files come from: syncing would replace its edits with the last pushed ones.
        if (IsExampleMod(repo))
        {
            return;
        }

        var files = Files
            .Where(file => File.Exists(PathIn(repo, file)) && !IsIgnored(repo, file))
            .ToList();
        if (files.Count == 0)
        {
            return;
        }

        // In CI the sdk-update job commits what sync changed. A job from before workflow syncing cannot
        // drop workflow changes from its commit when its token may not push them, so its update would
        // fail on every release: leave the workflows for a local sync to replace.
        var sdkUpdate = PathIn(repo, SdkUpdate);
        if (files.Any(IsWorkflow) && IsGitHubActions() && File.Exists(sdkUpdate) && !HandlesWorkflowUpdates(File.ReadAllText(sdkUpdate)))
        {
            Console.Error.WriteLine(
                $"warning: {RelativePath(SdkUpdate)} predates workflow syncing, so workflows are not updated in GitHub Actions. Run rim-mod-tool sync locally once and commit the result.");
            files.RemoveAll(IsWorkflow);
        }

        foreach (var file in files)
        {
            string content;
            try
            {
                content = download(file);
            }
            catch (ToolException exception)
            {
                Console.Error.WriteLine($"warning: {RelativePath(file)} was not updated. {exception.Message}");
                continue;
            }

            if (Prepare(repo, file, content) is not { } prepared)
            {
                Console.Error.WriteLine($"warning: {RelativePath(file)} was not updated: the downloaded file is not that file.");
                continue;
            }

            writer.Write(PathIn(repo, file), prepared);
        }
    }

    /// <summary>
    /// Adds <see cref="FormatToolId"/> to the mod's local tools with <c>dotnet tool install</c>, unless the mod
    /// has it at any version, so the <c>.editorconfig</c> it came with can be applied. A failure is a warning.
    /// </summary>
    public static void InstallFormatToolIfNeeded(RepoLayout repo)
    {
        if (!File.Exists(PathIn(repo, EditorConfig)) || IsIgnored(repo, EditorConfig))
        {
            return;
        }

        var dotnet = DotnetLocator.Resolve(null);
        try
        {
            var (listExit, listed, _) = ProcessRunner.Capture(dotnet, ["tool", "list", "--local"], repo.Root);
            if (listExit == 0 && listed.Contains(FormatToolId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // Not captured: the package is large, so the download's progress must show rather than look like a hang.
            Console.WriteLine($"Installing {FormatToolId} (a large package, this can take a few minutes)...");
            var exitCode = ProcessRunner.Run(
                dotnet,
                ["tool", "install", FormatToolId, "--local", "--create-manifest-if-needed"],
                repo.Root);
            if (exitCode != 0)
            {
                Console.Error.WriteLine($"warning: {FormatToolId} was not added to the tool manifest (dotnet tool install exited with {exitCode}).");
            }
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine($"warning: {FormatToolId} was not added to the tool manifest: {exception.Message}");
        }
    }

    /// <summary>
    /// Downloads each of <paramref name="files"/> the mod lacks and writes it, so sync keeps it current from
    /// then on; a file the mod already has is left as it is. Every file is downloaded before any is written,
    /// so a failure adds nothing.
    /// </summary>
    /// <param name="installFormatTool">Adds the format tool when .editorconfig is written; null does not.</param>
    /// <returns>The files added, by file name.</returns>
    public static IReadOnlyList<string> Include(RepoLayout repo, IEnumerable<string> files, Func<string, string> download, Action<RepoLayout>? installFormatTool = null)
    {
        var missing = files.Distinct().Where(file => !File.Exists(PathIn(repo, file))).ToList();
        var contents = missing.Select(file =>
            Prepare(repo, file, download(file))
            ?? throw new ToolException($"Could not include {RelativePath(file)}: the file downloaded from {SourceUrl(file)} is not that file.")).ToList();

        var writer = new GeneratedFileWriter(check: false);
        for (var i = 0; i < missing.Count; i++)
        {
            writer.Write(PathIn(repo, missing[i]), contents[i]);
            if (missing[i] == EditorConfig)
            {
                installFormatTool?.Invoke(repo);
            }
        }

        return missing;
    }

    /// <summary>
    /// The content to write for a downloaded file: as downloaded for a workflow or .editorconfig, with the
    /// mod's names for AGENTS.md; null when the content is not the file asked for (an error page, another file).
    /// </summary>
    internal static string? Prepare(RepoLayout repo, string file, string content) =>
        file switch
        {
            _ when IsWorkflow(file) => LooksLikeWorkflow(content, ShortName(file)) ? content : null,
            EditorConfig => LooksLikeEditorConfig(content) ? content : null,
            _ => LooksLikeAgents(content) ? AdaptAgents(content, repo) : null,
        };

    /// <summary>Named sets of synced files, which the ignore and include commands take in place of each file.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Sets =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["workflows"] = Workflows,
        };

    /// <summary>Other names for a synced file: <c>style</c> for <c>.editorconfig</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["style"] = EditorConfig,
        };

    /// <summary>The names the ignore and include commands take: each set, each file, then each alias.</summary>
    public static IEnumerable<string> Names => Sets.Keys.Concat(Files.Select(ShortName)).Concat(Aliases.Keys);

    /// <summary>
    /// The synced file names for <paramref name="names"/>, in order and without repeats. Each is a file
    /// (<c>sdk-update</c>, <c>build.yml</c>, <c>.github/workflows/build.yml</c>, <c>agents</c>,
    /// <c>AGENTS.md</c>, <c>style</c> for <c>.editorconfig</c>) or a set (<c>workflows</c>), ignoring case. Every name is checked before any is
    /// used, so a typo is reported before anything changes.
    /// </summary>
    public static IReadOnlyList<string> Resolve(IEnumerable<string> names) =>
        names.SelectMany(Resolve).Distinct().ToList();

    /// <inheritdoc cref="Resolve(IEnumerable{string})"/>
    public static IReadOnlyList<string> Resolve(string name)
    {
        var fileName = Path.GetFileName(name.Trim().Replace('\\', '/').TrimEnd('/'));
        if (Sets.TryGetValue(fileName, out var set))
        {
            return set;
        }

        if (Aliases.TryGetValue(fileName, out var aliased))
        {
            return [aliased];
        }

        var match = Files.FirstOrDefault(file =>
            string.Equals(file, fileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(ShortName(file), fileName, StringComparison.OrdinalIgnoreCase));

        return match is not null
            ? [match]
            : throw new ToolException($"Unknown file '{name}'. Expected one of: {string.Join(", ", Names)}.");
    }

    /// <summary>The file, in the mod's root, that keeps a synced file as it is: <c>sdk-update.ignore</c>, <c>build.ignore</c>, <c>AGENTS.ignore</c>.</summary>
    public static string IgnoreFileName(string file) => $"{ShortName(file)}.ignore";

    /// <summary>Whether the mod is ExampleMod itself, the source of the synced files.</summary>
    internal static bool IsExampleMod(RepoLayout repo) =>
        string.Equals(repo.StaticProperties().ModName, ExampleModName, StringComparison.Ordinal);

    internal static bool IsIgnored(RepoLayout repo, string file) =>
        File.Exists(Path.Combine(repo.Root, IgnoreFileName(file)));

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

    /// <summary>
    /// Whether <paramref name="content"/> is ExampleMod's .editorconfig: the top-level file (<c>root = true</c>)
    /// with a <c>[*.cs]</c> section, as opposed to an HTML error page.
    /// </summary>
    internal static bool LooksLikeEditorConfig(string content)
    {
        var lines = XmlIo.Normalize(content).TrimStart('\uFEFF').Split('\n').Select(line => line.Trim()).ToList();
        return lines.Contains("root = true") && lines.Contains("[*.cs]");
    }

    /// <summary>Whether <paramref name="content"/> is ExampleMod's AGENTS.md: a Markdown file titled <c># AGENTS.md</c> about the tool.</summary>
    internal static bool LooksLikeAgents(string content) =>
        XmlIo.Normalize(content).TrimStart('\uFEFF').Split('\n').FirstOrDefault()?.TrimEnd() == "# AGENTS.md"
        && content.Contains("rim-mod-tool", StringComparison.Ordinal);

    /// <summary>
    /// ExampleMod's AGENTS.md with its names replaced by the mod's: the project file, the solution (lines
    /// naming it are dropped when the mod has none), the build folder and, elsewhere, the mod name.
    /// </summary>
    internal static string AdaptAgents(string content, RepoLayout repo)
    {
        var properties = repo.StaticProperties();
        var buildDir = Path.GetRelativePath(repo.Root, properties.ModOutputDir).Replace('\\', '/');
        var solution = repo.SolutionFile is null ? null : Path.GetFileName(repo.SolutionFile);

        var lines = XmlIo.Normalize(content).Split('\n')
            .Where(line => solution is not null || !line.Contains($"{ExampleModName}.slnx", StringComparison.Ordinal))
            .Select(line => line
                .Replace($"{ExampleModName}.csproj", Path.GetFileName(repo.ProjectFile), StringComparison.Ordinal)
                .Replace($"{ExampleModName}.slnx", solution ?? "", StringComparison.Ordinal)
                .Replace($"build/{ExampleModName}/", $"{buildDir}/", StringComparison.Ordinal)
                .Replace(ExampleModName, properties.ModName, StringComparison.Ordinal));

        return string.Join('\n', lines);
    }
}
