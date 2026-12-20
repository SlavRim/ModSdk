using System.CommandLine;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.SdkTool;

/// <summary>Options shared by several commands. Each instance may belong to many commands.</summary>
internal static class SdkOptions
{
    public static readonly Option<string?> Repo = new("--repo")
    {
        Description = "The SDK repository. Defaults to the nearest folder at or above the current one with ModSDK.slnx.",
        HelpName = "DIR",
    };

    public static readonly Option<string?> Dotnet = new("--dotnet")
    {
        Description = "The dotnet executable to use. Defaults to DOTNET_ROOT, the user install, then PATH.",
        HelpName = "PATH",
    };

    public static SdkRepo FindRepo(ParseResult result) => SdkRepo.Find(result.GetValue(Repo));

    public static string DotnetPath(ParseResult result) => DotnetLocator.Resolve(result.GetValue(Dotnet));
}
