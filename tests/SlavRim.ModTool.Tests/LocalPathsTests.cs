using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Tests;

[Collection(EnvironmentCollection.Name)]
public class LocalPathsTests
{
    [Fact]
    public void FindInstallDir_UsesTheVersionSpecificInstall()
    {
        using var mod = new TestMod("1.6", "1.7");
        var game16 = Game(mod, "game16", "1.6.4500 rev1");
        var game17 = Game(mod, "game17", "1.7.4600 rev1");
        LocalPaths.Write(mod.PathOf("LocalPaths.props"), [("1.6", game16), ("1.7", game17)]);

        Assert.Equal(Slash(game16), LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.6"));
        Assert.Equal(Slash(game17), LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.7"));
    }

    [Fact]
    public void Write_ProducesOneConditionalGameDirPerVersion()
    {
        using var mod = new TestMod("1.6", "1.7");
        LocalPaths.Write(mod.PathOf("LocalPaths.props"), [("1.7", mod.PathOf("game17"))]);

        var gameDir = System.Xml.Linq.XDocument.Load(mod.PathOf("LocalPaths.props")).Descendants("GameDir").Single();
        Assert.Equal("'$(GameVersion)' == '1.7'", gameDir.Attribute("Condition")!.Value);
        Assert.Equal(Slash(mod.PathOf("game17")), gameDir.Value);
    }

    [Fact]
    public void FindInstallDir_ReadsGameDirInsideAWhenBlock()
    {
        using var mod = new TestMod("1.6", "1.7");
        var game16 = Game(mod, "game16", "1.6.4500 rev1");
        File.WriteAllText(
            mod.PathOf("LocalPaths.props"),
            $"""
            <Project><Choose>
              <When Condition="'$(GameVersion)' == '1.6'"><PropertyGroup><GameDir>{game16}</GameDir></PropertyGroup></When>
            </Choose></Project>
            """);

        WithGameDirEnvironment(null, () =>
            Assert.Equal(game16, LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.6")));
    }

    [Fact]
    public void FindInstallDir_IgnoresAGenericInstallOfAnotherVersion()
    {
        using var mod = new TestMod("1.6", "1.7");
        var game17 = Game(mod, "game17", "1.7.4600 rev1");
        File.WriteAllText(
            mod.PathOf("LocalPaths.props"),
            $"<Project><PropertyGroup><GameDir>{game17}</GameDir></PropertyGroup></Project>");

        WithGameDirEnvironment(null, () =>
        {
            Assert.Equal(game17, LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.7"));
            Assert.NotEqual(game17, LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.6"));
        });
    }

    [Fact]
    public void FindInstallDir_IgnoresGameDirEnvironmentOfAnotherVersion()
    {
        using var mod = new TestMod("1.6");
        var game17 = Game(mod, "game17", "1.7.4600 rev1");

        WithGameDirEnvironment(game17, () =>
        {
            Assert.NotEqual(game17, LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.6"));
            Assert.Equal(game17, LocalPaths.FindInstallDir(mod.PathOf("LocalPaths.props"), "1.7"));
        });
    }

    private static void WithGameDirEnvironment(string? value, Action action)
    {
        var previous = Environment.GetEnvironmentVariable("GAME_DIR");
        Environment.SetEnvironmentVariable("GAME_DIR", value);
        try
        {
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("GAME_DIR", previous);
        }
    }

    private static string Game(TestMod mod, string name, string versionText)
    {
        var directory = mod.PathOf(name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Version.txt"), versionText);
        return directory;
    }

    private static string Slash(string path) => SteamLocator.EnsureTrailingSlash(path);
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EnvironmentCollection
{
    public const string Name = "Process environment";
}
