using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

/// <summary>Adds ExampleMod files the mod lacks, which sync then keeps current.</summary>
public static class IncludeCommand
{
    private static readonly Argument<string[]> Files = new("file")
    {
        Description = $"The files to add: {string.Join(", ", ExampleModSync.Names)} (workflows is every workflow).",
        Arity = ArgumentArity.OneOrMore,
    };

    public static Command Create() =>
        new Command("include", $"Download the ExampleMod workflows ({string.Join(", ", ExampleModSync.Workflows.Select(ExampleModSync.ShortName))}), {ExampleModSync.Agents} or {ExampleModSync.EditorConfig} the mod does not have " +
                               $"({ExampleModSync.Agents} with the mod's names), so sync keeps them current from then on. A file the mod already has is left as it is.")
            .With(Files)
            .WithAction(result => Run(CommonOptions.Repo(result), result.GetValue(Files)!, ExampleModSync.Download, ExampleModSync.InstallFormatToolIfNeeded));

    public static int Run(RepoLayout repo, IReadOnlyList<string> files, Func<string, string> download, Action<RepoLayout>? installFormatTool = null)
    {
        // Resolve every name first, so a typo changes nothing.
        var resolved = ExampleModSync.Resolve(files);
        var added = ExampleModSync.Include(repo, resolved, download, installFormatTool);

        foreach (var file in resolved)
        {
            var relative = ExampleModSync.RelativePath(file);
            var state = added.Contains(file) ? $"Added {relative}" : $"{relative} already exists, left as it is";
            Console.WriteLine(ExampleModSync.IsIgnored(repo, file)
                ? $"{state}. {ExampleModSync.IgnoreFileName(file)} keeps sync from updating it; rim-mod-tool ignore -r {ExampleModSync.ShortName(file)} deletes that."
                : $"{state}. sync keeps it current.");
        }

        return 0;
    }
}
