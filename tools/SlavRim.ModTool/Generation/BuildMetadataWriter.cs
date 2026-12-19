using SlavRim.ModTool.Infrastructure;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// Adds ExampleMod's <c>src/BuildMetadata.cs</c> to a mod: a class that reads the build information the SDK
/// writes into the assembly as <c>AssemblyMetadata</c> attributes (mod version, game version, commit, ...).
/// </summary>
public static class BuildMetadataWriter
{
    /// <summary>The file's name; it goes in the project folder (src/).</summary>
    public const string FileName = "BuildMetadata.cs";

    /// <summary>
    /// Writes the file unless the project already has a <c>BuildMetadata.cs</c> anywhere in its sources.
    /// Returns the path written, or null when it was left alone.
    /// </summary>
    public static string? AddIfMissing(RepoLayout repo)
    {
        var projectDir = Path.GetDirectoryName(repo.ProjectFile)!;
        if (FindExisting(projectDir) is not null)
        {
            return null;
        }

        var path = Path.Combine(projectDir, FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Render(RootNamespace(repo.ProjectFile)));
        return path;
    }

    /// <summary>A BuildMetadata.cs in the project's sources (outside bin/ and obj/), or null.</summary>
    internal static string? FindExisting(string projectDir) =>
        Directory.EnumerateFiles(projectDir, FileName, SearchOption.AllDirectories)
            .FirstOrDefault(file => !Path.GetRelativePath(projectDir, file)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment.Equals("bin", StringComparison.OrdinalIgnoreCase) || segment.Equals("obj", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The project's RootNamespace, or the SDK's default: the project name with spaces turned into dots.</summary>
    internal static string RootNamespace(string projectFile) =>
        ModProperties.ReadProperty(projectFile, "RootNamespace")
        ?? Path.GetFileNameWithoutExtension(projectFile).Replace(' ', '.');

    /// <summary>The file's content; the same as ExampleMod's src/BuildMetadata.cs apart from the namespace.</summary>
    public static string Render(string rootNamespace) =>
        $$"""
        namespace {{rootNamespace}};

        /// <summary>
        /// Build information written into the assembly at compile time.
        /// Useful for verifying which DLL the game actually loaded.
        /// </summary>
        public static class BuildMetadata
        {
            public static string ModName => Get(nameof(ModName));
            /// <summary>The mod version, from the nearest vX.Y.Z git tag (for example 1.2.0, or 1.2.1-dev.3 after it).</summary>
            public static string Version => Get(nameof(Version));
            public static string GameVersion => Get(nameof(GameVersion));
            public static string TargetFramework => Get(nameof(TargetFramework));
            public static string Configuration => Get(nameof(Configuration));
            public static string Commit => Get(nameof(Commit));

            public static string Summary =>
                $"{Version}, target {GameVersion} ({TargetFramework}), {Configuration}, commit {Commit}";

            private static string Get(string key)
            {
                var prefix = typeof(BuildMetadata).Assembly.GetName().Name;
                return typeof(BuildMetadata).Assembly
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(attribute => attribute.Key == $"{prefix}.{key}")
                    ?.Value ?? "unknown";
            }
        }

        """;
}
