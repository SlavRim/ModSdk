using SlavRim.ModTool.Commands;
using SlavRim.ModTool.Infrastructure;

var command = args.Length > 0 ? args[0].ToLowerInvariant() : "help";

if (command is "help" or "--help" or "-h")
{
    PrintHelp();
    return 0;
}

try
{
    var cli = CommandLine.Parse(args.Skip(1));
    var repo = RepoLayout.Discover(cli.Get("root"));

    return command switch
    {
        "sync-versions" => SyncVersionsCommand.Run(repo, cli),
        "add-version" => AddVersionCommand.Run(repo, cli),
        "update" => UpdateCommand.Run(repo, cli),
        "setup" => SetupCommand.Run(repo, cli),
        "build" => BuildCommand.Run(repo, cli),
        "dev" => DevCommand.Run(repo, cli),
        "verify" => VerifyCommand.Run(repo, cli),
        "matrix" => MatrixCommand.Run(repo, cli),
        "package" => PackageCommand.Run(repo, cli),
        _ => UnknownCommand(command),
    };
}
catch (Exception exception)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"error: unknown command '{command}'.");
    PrintHelp();
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("Usage: rim-mod-tool <command> [options] [--root MOD_FOLDER]");
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  sync-versions [--check]");
    Console.WriteLine("  update [--check] [--no-restore] [--dotnet PATH]");
    Console.WriteLine("  add-version --version 1.8 --ref-package 1.8.5033 [--target-framework net10.0]");
    Console.WriteLine("              [--executable RimWorld.exe] [--managed-subdir PATH]");
    Console.WriteLine("              [--local-refs] [--experimental] [--make-default]");
    Console.WriteLine("  setup [--force] [--rimworld-dir PATH]...");
    Console.WriteLine("  build [--version 1.7] [--release] [--deploy] [--local-refs] [--dotnet PATH]");
    Console.WriteLine("  dev [--version 1.7] [--release] [--no-deploy] [--no-launch] [--no-tail] [--nuget-refs]");
    Console.WriteLine("  verify [--version 1.7] [--no-build] [--release] [--allow-experimental] [--local-refs] [--dotnet PATH]");
    Console.WriteLine("  matrix");
    Console.WriteLine("  package [--artifacts artifacts] [--output ExampleMod.zip]");
}
