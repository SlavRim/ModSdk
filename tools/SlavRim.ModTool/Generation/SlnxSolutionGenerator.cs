using System.Xml.Linq;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class SlnxSolutionGenerator
{
    public static string Update(string current, VersionTable table, string projectFile, string solutionFile)
    {
        var document = XDocument.Parse(current);
        var root = document.Root
            ?? throw new InvalidOperationException("The solution file has no root element.");

        if (!string.Equals(root.Name.LocalName, "Solution", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Expected a Solution root element in the .slnx file.");
        }

        var configurations = root
            .Elements()
            .FirstOrDefault(element => element.Name.LocalName == "Configurations");

        if (configurations is null)
        {
            configurations = new XElement("Configurations");
            root.AddFirst(configurations);
        }

        foreach (var buildType in configurations
                     .Elements()
                     .Where(element => element.Name.LocalName == "BuildType")
                     .ToList())
        {
            buildType.Remove();
        }

        var versions = table.Versions
            .OrderByDescending(version =>
                string.Equals(version.Version, table.DefaultVersion, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var first = configurations.Elements().FirstOrDefault();
        foreach (var version in versions)
        {
            var debug = new XElement("BuildType", new XAttribute("Name", $"{version.Version}_DEBUG"));
            var release = new XElement("BuildType", new XAttribute("Name", version.Version));

            if (first is null)
            {
                configurations.Add(debug);
                configurations.Add(release);
            }
            else
            {
                first.AddBeforeSelf(debug);
                first.AddBeforeSelf(release);
            }
        }

        var solutionDirectory = Path.GetDirectoryName(solutionFile)!;
        var projectPath = Path.GetRelativePath(solutionDirectory, projectFile).Replace('\\', '/');
        var projectExists = root
            .Descendants()
            .Any(element =>
                element.Name.LocalName == "Project"
                && string.Equals(
                    ((string?)element.Attribute("Path"))?.Replace('\\', '/'),
                    projectPath,
                    StringComparison.OrdinalIgnoreCase));

        if (!projectExists)
        {
            root.Add(new XElement("Project", new XAttribute("Path", projectPath)));
        }

        return XmlIo.Save(document);
    }
}
