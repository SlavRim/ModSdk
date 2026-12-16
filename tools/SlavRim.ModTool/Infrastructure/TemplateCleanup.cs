using System.Text.RegularExpressions;

namespace SlavRim.ModTool.Infrastructure;

/// <summary>
/// Removes files that only make sense in the SlavRim/ExampleMod repository from mods copied
/// from it. They are harmless in a copy (the workflow skips itself), only clutter.
/// </summary>
public static class TemplateCleanup
{
    public const string ExampleRepository = "SlavRim/ExampleMod";

    /// <summary>The workflow that keeps ExampleMod on the latest SDK, relative to the mod root.</summary>
    public static readonly string SdkUpdateWorkflow = Path.Combine(".github", "workflows", "sdk-update.yml");

    /// <summary>
    /// Text that marks the workflow as ExampleMod's own, so a mod's own sdk-update.yml is never
    /// deleted: its job runs only in the example repository.
    /// </summary>
    private const string Marker = "github.repository == '" + ExampleRepository + "'";

    /// <summary>
    /// Deletes ExampleMod's sdk-update workflow unless the mod is the example repository itself
    /// (its git origin is SlavRim/ExampleMod). Returns the deleted file, or null.
    /// </summary>
    public static string? RemoveExampleOnlyFiles(RepoLayout repo) =>
        RemoveExampleOnlyFiles(repo.Root, GetOriginUrl(repo.Root));

    public static string? RemoveExampleOnlyFiles(string root, string? originUrl)
    {
        var path = Path.Combine(root, SdkUpdateWorkflow);
        if (IsExampleRepository(originUrl) || !File.Exists(path) || !File.ReadAllText(path).Contains(Marker, StringComparison.Ordinal))
        {
            return null;
        }

        File.Delete(path);
        return path;
    }

    /// <summary>
    /// True for any clone URL of SlavRim/ExampleMod: https or ssh, with or without .git.
    /// </summary>
    public static bool IsExampleRepository(string? originUrl) =>
        originUrl is not null
        && Regex.IsMatch(
            originUrl.Trim(),
            @"[/:]" + Regex.Escape(ExampleRepository) + @"(\.git)?/?$",
            RegexOptions.IgnoreCase);

    private static string? GetOriginUrl(string root) =>
        ProcessRunner.TryCaptureOutput("git", ["-C", root, "remote", "get-url", "origin"], root);
}
