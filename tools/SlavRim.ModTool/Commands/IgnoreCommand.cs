using System.CommandLine;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Generation;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Commands;

/// <summary>Creates (or with --remove, deletes) the files that keep sync from replacing a file copied from ExampleMod.</summary>
public static class IgnoreCommand
{
    private static readonly Argument<string[]> Files = new("file")
    {
        Description = $"The files to keep as they are: {string.Join(", ", ExampleModSync.Names)} (workflows is every workflow).",
        Arity = ArgumentArity.OneOrMore,
    };

    private static readonly Option<bool> Remove = new("--remove", "-r")
    {
        Description = "Delete the ignore files instead, so sync updates those files again.",
    };

    public static Command Create() =>
        new Command("ignore", $"Keep the ExampleMod workflows ({string.Join(", ", ExampleModSync.Workflows.Select(ExampleModSync.ShortName))}) or {ExampleModSync.Agents} from being replaced by sync, " +
                              $"by creating their ignore files in the mod root ({string.Join(", ", ExampleModSync.Files.Select(ExampleModSync.IgnoreFileName))}).")
            .With(Files, Remove)
            .WithAction(result => Run(CommonOptions.Repo(result), result.GetValue(Files)!, result.GetValue(Remove)));

    public static int Run(RepoLayout repo, IReadOnlyList<string> files, bool remove = false)
    {
        // Resolve every name first, so a typo changes nothing.
        var resolved = ExampleModSync.Resolve(files);

        foreach (var file in resolved)
        {
            var name = ExampleModSync.IgnoreFileName(file);
            var path = Path.Combine(repo.Root, name);
            var relative = ExampleModSync.RelativePath(file);
            if (remove)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    Console.WriteLine($"Deleted {name}: sync updates {relative} again.");
                }
                else
                {
                    Console.WriteLine($"{name} does not exist: sync already updates {relative}.");
                }
            }
            else if (File.Exists(path))
            {
                Console.WriteLine($"{name} already exists: sync keeps {relative} as it is.");
            }
            else
            {
                File.WriteAllText(path, "");
                Console.WriteLine($"Created {name}: sync keeps {relative} as it is. Commit it so the sdk-update job does too.");
            }
        }

        return 0;
    }
}
