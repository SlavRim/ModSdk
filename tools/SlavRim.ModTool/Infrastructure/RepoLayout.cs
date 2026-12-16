using System.Text.Json;
using System.Xml.Linq;

namespace SlavRim.ModTool.Infrastructure;

public sealed class RepoLayout
{
    private ModProperties? _properties;

    private RepoLayout(string root, string projectFile, string? solutionFile)
    {
        Root = root;
        ProjectFile = projectFile;
        SolutionFile = solutionFile;
    }

    public string Root { get; }
    public string ProjectFile { get; }
    public string? SolutionFile { get; }
    public string VersionsFile => Path.Combine(Root, "versions.json");
    public string ReadmeFile => Path.Combine(Root, "README.md");
    public string LocalPathsFile => Path.Combine(Root, "LocalPaths.props");
    public string LaunchSettingsFile => Path.Combine(Root, "src", "Properties", "launchSettings.json");
    public string GeneratedDir => Path.Combine(Root, "Generated");
    public string VersionsPropsFile => Path.Combine(GeneratedDir, "Versions.g.props");
    public string VersionSelectionFile => Path.Combine(GeneratedDir, "VersionSelection.g.props");

    public static RepoLayout Discover(string? explicitRoot = null)
    {
        var root = explicitRoot is null
            ? FindRoot()
            : Path.GetFullPath(explicitRoot);

        if (!File.Exists(Path.Combine(root, "versions.json")))
        {
            throw new InvalidOperationException($"No versions.json in {root}. Pass --root <mod-folder>.");
        }

        var sourceDirectory = Path.Combine(root, "src");
        var projects = Directory.Exists(sourceDirectory)
            ? Directory.GetFiles(sourceDirectory, "*.csproj", SearchOption.TopDirectoryOnly)
            : [];
        if (projects.Length != 1)
        {
            throw new InvalidOperationException($"Expected exactly one .csproj in {sourceDirectory}, found {projects.Length}.");
        }

        var solutions = Directory.GetFiles(root, "*.sln", SearchOption.TopDirectoryOnly)
            .Concat(Directory.GetFiles(root, "*.slnx", SearchOption.TopDirectoryOnly))
            .ToArray();

        if (solutions.Length > 1)
        {
            throw new InvalidOperationException($"Expected at most one .sln or .slnx in {root}, found {solutions.Length}.");
        }

        return new RepoLayout(root, projects[0], solutions.FirstOrDefault());
    }

    /// <summary>
    /// The mod's layout as MSBuild evaluates it, so ModName, AssemblyName, PackageId, AssetsDir and ModBuildDir
    /// set anywhere (the project, Directory.Build.props, conditions) are honored. Evaluated once.
    /// </summary>
    public ModProperties Properties(string dotnet) => _properties ??= ModProperties.Evaluate(this, dotnet);

    /// <summary>Properties without running MSBuild: Assets/ and build/ at the root, names from the project file.</summary>
    public ModProperties StaticProperties() => ModProperties.FromProjectFile(this);

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "versions.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not find a mod folder (versions.json) in the current directory or its parents. Pass --root <mod-folder>.");
    }
}

/// <param name="PackageId">The PackageId the project sets (written to About.xml as packageId), or null when it sets none.</param>
public sealed record ModProperties(string ModName, string AssemblyName, string? PackageId, string AssetsDir, string ModBuildDir)
{
    // ModPackageId is PackageId as the project sets it, before the .NET SDK defaults it to AssemblyName.
    private static readonly string[] Names = ["ModName", "AssemblyName", "ModPackageId", "AssetsDir", "ModBuildDir"];

    /// <summary>build/&lt;ModName&gt;: the packaged mod with every built game version.</summary>
    public string ModOutputDir => Path.Combine(ModBuildDir, ModName);

    public string VersionOutputDir(string version) => Path.Combine(ModOutputDir, version);
    public string VersionAssemblyDir(string version) => Path.Combine(VersionOutputDir(version), "Assemblies");
    public string AboutDir => Path.Combine(AssetsDir, "About");

    internal static ModProperties Evaluate(RepoLayout repo, string dotnet)
    {
        var arguments = new List<string> { "msbuild", repo.ProjectFile, "-nologo" };
        arguments.AddRange(Names.Select(name => $"-getProperty:{name}"));

        string? failure;
        try
        {
            var (exitCode, output, error) = ProcessRunner.Capture(dotnet, arguments, repo.Root);
            if (exitCode == 0)
            {
                using var document = JsonDocument.Parse(output);
                var properties = document.RootElement.GetProperty("Properties");
                string Read(string name) => properties.GetProperty(name).GetString() ?? string.Empty;

                var fallback = FromProjectFile(repo);
                return new ModProperties(
                    NonEmpty(Read("ModName"), fallback.ModName),
                    NonEmpty(Read("AssemblyName"), fallback.AssemblyName),
                    NullIfEmpty(Read("ModPackageId")),
                    NonEmpty(TrimSlash(Read("AssetsDir")), fallback.AssetsDir),
                    NonEmpty(TrimSlash(Read("ModBuildDir")), fallback.ModBuildDir));
            }

            failure = FirstLine(output) ?? FirstLine(error) ?? $"exit code {exitCode}";
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            failure = exception.Message;
        }

        Console.Error.WriteLine($"warning: could not evaluate {Path.GetFileName(repo.ProjectFile)} ({failure}); assuming the default layout.");
        return FromProjectFile(repo);
    }

    internal static ModProperties FromProjectFile(RepoLayout repo)
    {
        var projectName = Path.GetFileNameWithoutExtension(repo.ProjectFile);
        return new ModProperties(
            ReadProperty(repo.ProjectFile, "ModName") ?? projectName,
            ReadProperty(repo.ProjectFile, "AssemblyName") ?? projectName,
            ReadProperty(repo.ProjectFile, "PackageId"),
            Path.Combine(repo.Root, "Assets"),
            Path.Combine(repo.Root, "build"));
    }

    /// <summary>An unconditional, literal property value from the project file itself, or null.</summary>
    internal static string? ReadProperty(string projectFile, string property)
    {
        var value = XDocument.Load(projectFile)
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == property && element.Attribute("Condition") is null)
            ?.Value
            .Trim();

        return string.IsNullOrEmpty(value) || value.Contains("$(", StringComparison.Ordinal) ? null : value;
    }

    private static string NonEmpty(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string TrimSlash(string path) => path.Length > 1 ? path.TrimEnd('/', '\\') : path;

    private static string? FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
}
