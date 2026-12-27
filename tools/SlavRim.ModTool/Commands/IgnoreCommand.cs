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
        Description = $"The files to keep as they are: {string.Join(", ", ExampleModSync.Names)} (workflows is every workflow), or description to never update the Workshop description on publish.",
        Arity = ArgumentArity.OneOrMore,
    };

    private static readonly Option<bool> Remove = new("--remove", "-r")
    {
        Description = "Delete the ignore files instead, so sync updates those files again.",
    };

    public static Command Create() =>
        new Command("ignore", $"Keep the ExampleMod workflows ({string.Join(", ", ExampleModSync.Workflows.Select(ExampleModSync.ShortName))}), {ExampleModSync.Agents} or {ExampleModSync.EditorConfig} from being replaced by sync, " +
                              $"by creating their ignore files in the mod root ({string.Join(", ", ExampleModSync.Files.Select(ExampleModSync.IgnoreFileName))}).")
            .With(Files, Remove)
            .WithAction(result => Run(CommonOptions.Repo(result), result.GetValue(Files)!, result.GetValue(Remove)));

    public static int Run(RepoLayout repo, IReadOnlyList<string> files, bool remove = false)
    {
        // Resolve every name first, so a typo changes nothing.
        var description = files.Where(file => string.Equals(file.Trim(), "description", StringComparison.OrdinalIgnoreCase)).ToList();
        var resolved = ExampleModSync.Resolve(files.Except(description));

        if (description.Count > 0)
        {
            Apply(repo, PublishCommand.DescriptionIgnoreFile, remove,
                "publish leaves the Workshop description of an existing item as it is",
                "publish updates the Workshop description again",
                "Commit it so every publisher skips it too.");
        }

        foreach (var file in resolved)
        {
            var relative = ExampleModSync.RelativePath(file);
            Apply(repo, ExampleModSync.IgnoreFileName(file), remove,
                $"sync keeps {relative} as it is", $"sync updates {relative} again",
                "Commit it so the sdk-update job does too.");
        }

        return 0;
    }

    private static void Apply(RepoLayout repo, string name, bool remove, string whenPresent, string whenAbsent, string advice)
    {
        var path = Path.Combine(repo.Root, name);
        if (remove)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                Console.WriteLine($"Deleted {name}: {whenAbsent}.");
            }
            else
            {
                Console.WriteLine($"{name} does not exist: {whenAbsent.Replace(" again", "", StringComparison.Ordinal)}.");
            }
        }
        else if (File.Exists(path))
        {
            Console.WriteLine($"{name} already exists: {whenPresent}.");
        }
        else
        {
            File.WriteAllText(path, "");
            Console.WriteLine($"Created {name}: {whenPresent}. {advice}");
        }
    }
}
