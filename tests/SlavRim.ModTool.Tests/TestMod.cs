using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Tests;

/// <summary>A throwaway mod folder: versions.json, src/TestMod.csproj, and Assets/.</summary>
public sealed class TestMod : IDisposable
{
    public TestMod(params string[] versions)
    {
        Root = Path.Combine(Path.GetTempPath(), "rim-mod-tool-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(Root, "src"));
        Directory.CreateDirectory(Path.Combine(Root, "Assets", "About"));

        File.WriteAllText(
            Path.Combine(Root, "src", "TestMod.csproj"),
            "<Project Sdk=\"SlavRim.ModSdk\"><PropertyGroup><ModName>TestMod</ModName><PackageId>Test.TestMod</PackageId></PropertyGroup></Project>");

        Table = new VersionTable
        {
            DefaultVersion = versions[^1],
            Versions = versions.Select(version => new VersionDefinition
            {
                Version = version,
                TargetFramework = "net48",
                RefPackage = version + ".1",
                Executable = "RimWorldWin64.exe",
                ManagedSubdir = "RimWorldWin64_Data/Managed",
            }).ToList(),
        };
        VersionTableStore.Save(Path.Combine(Root, "versions.json"), Table);
    }

    public string Root { get; }
    public VersionTable Table { get; }

    public string PathOf(params string[] parts) => Path.Combine([Root, .. parts]);

    public string Write(string relativePath, string content = "x")
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
