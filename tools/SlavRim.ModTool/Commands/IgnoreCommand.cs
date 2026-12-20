using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

/// <summary>Creates (or with --remove, deletes) the files that keep sync from replacing a workflow.</summary>
public static class IgnoreCommand
{
    private static readonly Argument<string[]> Workflows = new("workflow")
    {
        Description = $"The workflows to keep as they are: {string.Join(", ", WorkflowSync.Workflows.Select(Path.GetFileNameWithoutExtension))}.",
        Arity = ArgumentArity.OneOrMore,
    };

    private static readonly Option<bool> Remove = new("--remove", "-r")
    {
        Description = "Delete the ignore files instead, so sync updates those workflows again.",
    };

    public static Command Create() =>
        new Command("ignore", "Keep ExampleMod workflows from being replaced by sync, by creating their ignore files in the mod root " +
                              $"({string.Join(", ", WorkflowSync.Workflows.Select(WorkflowSync.IgnoreFileName))}).")
            .With(Workflows, Remove)
            .WithAction(result => Run(CommonOptions.Repo(result), result.GetValue(Workflows)!, result.GetValue(Remove)));

    public static int Run(RepoLayout repo, IReadOnlyList<string> workflows, bool remove = false)
    {
        // Resolve every name first, so a typo changes nothing.
        var resolved = workflows.Select(Resolve).Distinct().ToList();

        foreach (var workflow in resolved)
        {
            var name = WorkflowSync.IgnoreFileName(workflow);
            var path = Path.Combine(repo.Root, name);
            if (remove)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    Console.WriteLine($"Deleted {name}: sync updates {WorkflowSync.RelativePath(workflow)} again.");
                }
                else
                {
                    Console.WriteLine($"{name} does not exist: sync already updates {WorkflowSync.RelativePath(workflow)}.");
                }
            }
            else if (File.Exists(path))
            {
                Console.WriteLine($"{name} already exists: sync keeps {WorkflowSync.RelativePath(workflow)} as it is.");
            }
            else
            {
                File.WriteAllText(path, "");
                Console.WriteLine($"Created {name}: sync keeps {WorkflowSync.RelativePath(workflow)} as it is. Commit it so the sdk-update job does too.");
            }
        }

        return 0;
    }

    /// <summary>The workflow file name for <c>sdk-update</c>, <c>build.yml</c> or <c>.github/workflows/build.yml</c>.</summary>
    internal static string Resolve(string name)
    {
        var fileName = Path.GetFileName(name.Trim().Replace('\\', '/'));
        var match = WorkflowSync.Workflows.FirstOrDefault(workflow =>
            string.Equals(workflow, fileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileNameWithoutExtension(workflow), fileName, StringComparison.OrdinalIgnoreCase));

        return match ?? throw new ToolException(
            $"Unknown workflow '{name}'. Expected one of: {string.Join(", ", WorkflowSync.Workflows.Select(Path.GetFileNameWithoutExtension))}.");
    }
}
