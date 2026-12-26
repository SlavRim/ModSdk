using System.CommandLine;
using SlavRim.SdkTool.Commands;

namespace SlavRim.SdkTool;

public static class SdkToolCli
{
    public static RootCommand CreateRootCommand()
    {
        var root = new RootCommand("Maintainer tooling for the SlavRim.ModSdk repository.");
        root.Subcommands.Add(PackCommand.Create());
        root.Subcommands.Add(TestCommand.Create());
        root.Subcommands.Add(PublishCommand.Create());
        return root;
    }
}
