namespace SlavRim.ModTool.Tests;

/// <summary>Paths in the ModSdk repository the tests run from.</summary>
internal static class SdkRepo
{
    /// <summary>The repository root: the nearest folder above the test output that holds ModSDK.slnx.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>The ExampleMod submodule, which is empty when it is not checked out.</summary>
    public static string ExampleMod => Path.Combine(Root, "ExampleMod");

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ModSDK.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"No ModSDK.slnx above {AppContext.BaseDirectory}.");
    }
}
