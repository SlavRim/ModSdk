using System.Xml.Linq;

namespace SlavRim.ModTool.Infrastructure;

public sealed class RepoLayout
{
    private RepoLayout(string root, string projectFile, string? solutionFile)
    {
        Root = root;
        ProjectFile = projectFile;
        SolutionFile = solutionFile;
        ModName = ReadProperty(projectFile, "ModName")
            ?? ReadProperty(Path.Combine(root, "Directory.Build.props"), "ModName")
            ?? Path.GetFileNameWithoutExtension(projectFile);
        AssemblyName = ReadProperty(projectFile, "AssemblyName") ?? Path.GetFileNameWithoutExtension(projectFile);
    }

    public string Root { get; }
    public string VersionsFile => Path.Combine(Root, "versions.json");
    public string ReadmeFile => Path.Combine(Root, "README.md");
    public string? SolutionFile { get; }
    public string ProjectFile { get; }
    public string ModName { get; }
    public string AssemblyName { get; }
    public string AssetsDir => Path.Combine(Root, "Assets");
    public string BuildDir => Path.Combine(Root, "build");
    public string ModOutputDir => Path.Combine(BuildDir, ModName);
    public string LocalPathsFile => Path.Combine(Root, "LocalPaths.props");
    public string LaunchSettingsExampleFile => Path.Combine(Root, "src", "Properties", "launchSettings.example.json");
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

        var projects = Directory.GetFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.TopDirectoryOnly);
        if (projects.Length != 1)
        {
            throw new InvalidOperationException($"Expected exactly one .csproj in {Path.Combine(root, "src")}, found {projects.Length}.");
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

    public string VersionOutputDir(string version) => Path.Combine(ModOutputDir, version);
    public string VersionAssemblyDir(string version) => Path.Combine(VersionOutputDir(version), "Assemblies");

    private static string FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "versions.json")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new InvalidOperationException("Could not find the repository root. Run the tool from the repository.");
    }

    private static string? ReadProperty(string projectFile, string property)
    {
        if (!File.Exists(projectFile))
        {
            return null;
        }

        var document = XDocument.Load(projectFile);
        return document
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == property)
            ?.Value
            .Trim();
    }
}
