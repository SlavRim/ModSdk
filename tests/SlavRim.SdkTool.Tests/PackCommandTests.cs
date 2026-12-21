using System.Xml.Linq;
using SlavRim.ModTool.Cli;
using SlavRim.SdkTool;
using SlavRim.SdkTool.Commands;

namespace SlavRim.SdkTool.Tests;

public class PackCommandTests
{
    [Theory]
    [InlineData("v0.4.6", "0.4.6")]
    [InlineData("v0.4.6\n", "0.4.6")]
    [InlineData("v1.0.0-rc.1", "1.0.0-rc.1")]
    [InlineData("v", null)]
    [InlineData("0.4.6", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void VersionFromTag_StripsTheV(string? tag, string? expected) =>
        Assert.Equal(expected, PackCommand.VersionFromTag(tag));

    [Fact]
    public void ParseGlobalPackagesFolder_ReadsThePath()
    {
        Assert.Equal("/home/me/.nuget/packages/", DotnetCli.ParseGlobalPackagesFolder("global-packages: /home/me/.nuget/packages/\n"));
        Assert.Equal(@"C:\Users\me\.nuget\packages\", DotnetCli.ParseGlobalPackagesFolder("global-packages: C:\\Users\\me\\.nuget\\packages\\\r\n"));
        Assert.Null(DotnetCli.ParseGlobalPackagesFolder("something else"));
    }

    private const string UserConfig =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
            <add key="nuget-local" value="/home/me/nuget-local" />
            <add key="relative" value="feeds/rel" />
          </packageSources>
          <disabledPackageSources>
            <add key="Relative" value="true" />
          </disabledPackageSources>
        </configuration>
        """;

    private static IReadOnlyList<PackCommand.NuGetSource> Sources => PackCommand.ReadSources(UserConfig, Path.GetFullPath("/home/me/.nuget/NuGet"));

    [Fact]
    public void ReadSources_ReadsNamesLocationsAndDisabledState() =>
        Assert.Equal(
            [
                new PackCommand.NuGetSource("nuget.org", "https://api.nuget.org/v3/index.json", false),
                new PackCommand.NuGetSource("nuget-local", Path.GetFullPath("/home/me/nuget-local"), false),
                new PackCommand.NuGetSource("relative", Path.GetFullPath("/home/me/.nuget/NuGet/feeds/rel"), true),
            ],
            Sources);

    [Theory]
    [InlineData("/home/me/nuget-local", "nuget-local", "None", "nuget-local")]
    [InlineData("/home/me/nuget-local/", "other-name", "None", "nuget-local")]
    [InlineData("/home/me/.nuget/NuGet/feeds/rel", "nuget-local", "Enable", "relative")]
    [InlineData("/home/me/new-feed", "new-local", "Add", "new-local")]
    public void PlanSource_AddsOrEnablesOnlyWhatIsMissing(string feed, string sourceName, string action, string name) =>
        Assert.Equal((Enum.Parse<PackCommand.SourceAction>(action), name), PackCommand.PlanSource(Sources, Path.GetFullPath(feed), sourceName, "NuGet.Config"));

    [Fact]
    public void PlanSource_RefusesANameTakenByAnotherSource() =>
        Assert.Throws<ToolException>(() => PackCommand.PlanSource(Sources, Path.GetFullPath("/home/me/new-feed"), "NUGET-LOCAL", "NuGet.Config"));

    [Fact]
    public void PlanSource_IgnoresSlashStyleAndCase() =>
        Assert.Equal(
            (PackCommand.SourceAction.None, "local"),
            PackCommand.PlanSource([new("local", "C:\\Users\\Me\\nuget-local", false)], "c:/users/me/nuget-local", "nuget-local", "NuGet.Config"));

    [Fact]
    public void SeedFiles_UseOnlyTheLocalFeedAndPinTheExactVersion()
    {
        var config = XDocument.Parse(PackCommand.LocalOnlyNuGetConfig("/feeds/a&b"));
        var sources = config.Root!.Element("packageSources")!;
        Assert.Equal("clear", sources.Elements().First().Name.LocalName);
        Assert.Equal("/feeds/a&b", Assert.Single(sources.Elements("add")).Attribute("value")!.Value);

        var project = XDocument.Parse(PackCommand.SeedProject(["SlavRim.ModSdk", "SlavRim.ModTool"], "0.4.6"));
        var downloads = project.Descendants("PackageDownload").ToList();
        Assert.Equal(["SlavRim.ModSdk", "SlavRim.ModTool"], downloads.Select(d => d.Attribute("Include")!.Value));
        Assert.All(downloads, d => Assert.Equal("[0.4.6]", d.Attribute("Version")!.Value));
    }

    [Fact]
    public void SdkRepo_ReleasesTheModPackagesAndItself()
    {
        var repo = new SdkRepo("/repo");

        Assert.Equal(["SlavRim.ModSdk", "SlavRim.ModTool"], repo.Packages.Keys);
        Assert.Equal(["SlavRim.ModSdk", "SlavRim.ModTool", "SlavRim.SdkTool"], repo.ReleasePackages.Keys);
        Assert.All(repo.ReleasePackages.Values, project => Assert.True(File.Exists(Path.Combine(RepoRoot, Path.GetRelativePath("/repo", project)))));
    }

    private static string RepoRoot
    {
        get
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, SdkRepo.SolutionFile)))
                {
                    return directory.FullName;
                }
            }

            throw new InvalidOperationException("Not inside the SDK repository.");
        }
    }

    [Fact]
    public void SdkRepo_ReadsVersionPropsAndRejectsOtherFolders()
    {
        var root = Directory.CreateTempSubdirectory("sdk-tool-test-");
        try
        {
            Assert.Throws<ToolException>(() => SdkRepo.Find(root.FullName));

            File.WriteAllText(Path.Combine(root.FullName, SdkRepo.SolutionFile), "<Solution />");
            var repo = SdkRepo.Find(root.FullName);
            Assert.Null(repo.VersionPropsVersion());

            File.WriteAllText(Path.Combine(root.FullName, "Version.props"),
                "<Project><PropertyGroup><Version> 1.2.3 </Version></PropertyGroup></Project>");
            Assert.Equal("1.2.3", repo.VersionPropsVersion());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(null, "0.4.7")]
    [InlineData("patch", "0.4.7")]
    [InlineData("minor", "0.5.0")]
    [InlineData("major", "1.0.0")]
    [InlineData("2.0.0", "2.0.0")]
    [InlineData("v0.4.6", "0.4.6")]
    public void ReleaseVersion_BumpsTheLatestTagOrTakesAnExplicitVersion(string? requested, string expected)
    {
        var root = Directory.CreateTempSubdirectory("sdk-tool-test-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, SdkRepo.SolutionFile), "<Solution />");
            foreach (var arguments in new[]
            {
                new[] { "init", "--quiet" },
                ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", "x"],
                ["tag", "v0.4.6"],
                ["tag", "v0.10.0-rc.1"],
            })
            {
                Assert.Equal(0, SlavRim.ModTool.Infrastructure.ProcessRunner.Capture("git", arguments, root.FullName).ExitCode);
            }

            Assert.Equal(expected, PackCommand.ReleaseVersion(SdkRepo.Find(root.FullName), requested));
            Assert.Throws<ToolException>(() => PackCommand.ReleaseVersion(SdkRepo.Find(root.FullName), "1.0"));
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(root.FullName, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("pack --release --reset", "--reset")]
    [InlineData("pack -r --feed /tmp/x", "--feed")]
    [InlineData("pack --output /tmp/x", "--output")]
    [InlineData("pack -r --no-tool", "--no-tool")]
    public void Pack_RejectsOptionsOfTheOtherMode(string commandLine, string option)
    {
        var error = new StringWriter();
        var exitCode = WithStandardError(error, () => SdkToolCli.CreateRootCommand().Parse(commandLine).Invoke());

        Assert.Equal(1, exitCode);
        Assert.Contains(option, error.ToString());
    }

    private static int WithStandardError(TextWriter writer, Func<int> action)
    {
        var original = Console.Error;
        Console.SetError(writer);
        try
        {
            return action();
        }
        finally
        {
            Console.SetError(original);
        }
    }

    [Fact]
    public void IsGlobalToolInstalled_FindsSlavRimModTool()
    {
        const string header = "Package Id           Version      Commands\n-------------------------------------------\n";
        Assert.True(PackCommand.IsGlobalToolInstalled(header + "slavrim.modtool      0.4.6        rim-mod-tool\n"));
        Assert.False(PackCommand.IsGlobalToolInstalled(header + "slavrim.modtoolkit   1.0.0        other\n"));
        Assert.False(PackCommand.IsGlobalToolInstalled(header));
    }

    [Fact]
    public void IsGlobalToolInstalled_FindsTheGivenPackage()
    {
        const string output = "Package Id           Version      Commands\n-------------------------------------------\n" +
                              "slavrim.modtool      0.4.6        rim-mod-tool\n";
        Assert.False(PackCommand.IsGlobalToolInstalled(output, "SlavRim.SdkTool"));
        Assert.True(PackCommand.IsGlobalToolInstalled(output + "slavrim.sdktool      0.4.6        rim-sdk-tool\n", "SlavRim.SdkTool"));
    }
}
