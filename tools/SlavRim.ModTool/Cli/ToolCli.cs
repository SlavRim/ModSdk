using System.CommandLine;
using SlavRim.ModTool.Commands;

namespace SlavRim.ModTool.Cli;

public static class ToolCli
{
    public static RootCommand CreateRootCommand()
    {
        var root = new RootCommand("Build, deploy, package, and publish multi-version RimWorld mods made with SlavRim.ModSdk.");
        root.Options.Add(CommonOptions.Root);

        root.Subcommands.Add(SyncCommand.Create());
        root.Subcommands.Add(IgnoreCommand.Create());
        root.Subcommands.Add(IncludeCommand.Create());
        root.Subcommands.Add(PullDescriptionCommand.Create());
        root.Subcommands.Add(AddVersionCommand.Create());
        root.Subcommands.Add(UpdateCommand.Create());
        root.Subcommands.Add(SetupCommand.Create());
        root.Subcommands.Add(BuildCommand.Create());
        root.Subcommands.Add(DevCommand.Create());
        root.Subcommands.Add(VerifyCommand.Create());
        root.Subcommands.Add(MatrixCommand.Create());
        root.Subcommands.Add(PackageCommand.Create());
        root.Subcommands.Add(PublishCommand.Create());
        root.Subcommands.Add(VersionCommand.Create());

        return root;
    }
}
