using System.Security;
using SlavRim.ModTool.Cli;
using SlavRim.ModTool.Infrastructure;

namespace SlavRim.SdkTool;

/// <summary>
/// Builds the packages to publish, checked the way CI checks them before a release: builds and tests the
/// solution in Release, packs every release package at the release version, and builds and verifies ExampleMod (at
/// the commit the submodule points at) against those packages. Only the output folder and temporary folders
/// change; the release version is removed from the global packages folder again afterwards.
/// </summary>
internal sealed class ReleasePack(SdkRepo repo, DotnetCli dotnet)
{
    public const string ExampleModFolder = "ExampleMod";

    public string DefaultOutput => Path.Combine(repo.Root, "artifacts", "packages");

    public void Run(string version, string? output = null)
    {
        output = Path.GetFullPath(output ?? DefaultOutput);

        // Fail fast on a missing submodule, before the long steps.
        var exampleCommit = ExampleModCommit();

        Step("Building the solution (Release)");
        dotnet.Run("build", Path.Combine(repo.Root, SdkRepo.SolutionFile), "-c", "Release", "--nologo");

        Step("Running the tests");
        dotnet.Run("test", Path.Combine(repo.Root, SdkRepo.SolutionFile), "-c", "Release", "--no-build", "--nologo");

        Step($"Packing {string.Join(", ", repo.ReleasePackages.Keys)} {version} into {output}");
        foreach (var project in repo.ReleasePackages.Values)
        {
            dotnet.Run("pack", project, "-c", "Release", "--no-build", $"-p:Version={version}", "-o", output, "--nologo");
        }

        var work = Directory.CreateTempSubdirectory("rim-sdk-tool-release-");
        try
        {
            ValidateExampleMod(exampleCommit, Path.Combine(work.FullName, ExampleModFolder), output, version);
        }
        finally
        {
            // An unpublished version must not stay cached: the published package would never replace it.
            dotnet.RemoveCached(repo.Packages.Keys, version, quiet: true);
            dotnet.ShutDownBuildServers();
            DeleteTree(work.FullName);
        }

        Console.WriteLine();
        Console.WriteLine($"Release packages {version} are in {output}:");
        foreach (var id in repo.ReleasePackages.Keys)
        {
            Console.WriteLine($"  {id}.{version}.nupkg");
        }
    }

    /// <summary>The ExampleMod commit HEAD's tree points at.</summary>
    private string ExampleModCommit()
    {
        var entry = ReleaseTag.Git(repo.Root, "ls-tree", "HEAD", ExampleModFolder).Output.Trim();
        var parts = entry.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries);
        if (parts is not [_, "commit", var commit, _])
        {
            throw new ToolException($"HEAD has no {ExampleModFolder} submodule to validate against.");
        }

        if (ReleaseTag.Git(Path.Combine(repo.Root, ExampleModFolder), "cat-file", "-e", $"{commit}^{{commit}}").ExitCode != 0)
        {
            throw new ToolException($"The {ExampleModFolder} submodule does not have commit {commit[..12]}. Run: git submodule update --init --recursive");
        }

        return commit;
    }

    private void ValidateExampleMod(string commit, string clone, string feed, string version)
    {
        Step($"Validating {ExampleModFolder} ({commit[..12]}) against {version}");

        // A clean copy at the pinned commit: no local paths (so NuGet references and no deploy, as in CI),
        // and the pins can be rewritten without touching the submodule.
        ReleaseTag.GitOrThrow(repo.Root, $"Could not clone {ExampleModFolder}", "clone", "--quiet", "--no-checkout", Path.Combine(repo.Root, ExampleModFolder), clone);
        ReleaseTag.GitOrThrow(clone, $"Could not check out {ExampleModFolder} {commit[..12]}", "checkout", "--quiet", "--detach", commit);
        File.WriteAllText(Path.Combine(clone, "NuGet.config"), ExampleNuGetConfig(feed));

        // The packages must come from the feed just packed; drop any stale copy of this version first.
        dotnet.RemoveCached(repo.Packages.Keys, version, quiet: true);

        RunModTool("update", "--root", clone, "--package-version", version, "--no-restore");
        RunModTool("sync", "--check", "--root", clone);
        RunModTool("verify", "--root", clone);
    }

    /// <summary>Runs rim-mod-tool as built from source by the solution build.</summary>
    private void RunModTool(params string[] arguments) =>
        dotnet.Run(["run", "--project", repo.Packages["SlavRim.ModTool"], "-c", "Release", "--no-build", "--", .. arguments]);

    /// <summary>NuGet.config.example, pointed at the feed: SlavRim.* only from the feed, the rest from nuget.org.</summary>
    internal static string ExampleNuGetConfig(string feed) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
            <add key="release-packages" value="{SecurityElement.Escape(feed)}" />
          </packageSources>
          <packageSourceMapping>
            <clear />
            <packageSource key="release-packages">
              <package pattern="SlavRim.*" />
            </packageSource>
            <packageSource key="nuget.org">
              <package pattern="*" />
            </packageSource>
          </packageSourceMapping>
        </configuration>
        """;

    private static void Step(string text)
    {
        Console.WriteLine();
        Console.WriteLine($"==> {text}");
    }

    /// <summary>Deletes a folder that may hold read-only git objects (which stop Directory.Delete on Windows).</summary>
    private static void DeleteTree(string path)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"warning: could not delete {path}: {exception.Message}");
        }
    }
}
