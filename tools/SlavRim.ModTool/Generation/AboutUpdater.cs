using System.Text.RegularExpressions;
using System.Xml.Linq;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static partial class AboutUpdater
{
    /// <summary>
    /// Sets supportedVersions from versions.json and, when <paramref name="packageId"/> is given,
    /// packageId from the project's PackageId.
    /// </summary>
    public static string Update(string current, VersionTable table, string? packageId = null)
    {
        var document = XDocument.Parse(current);
        var root = document.Root
            ?? throw new InvalidOperationException("About.xml has no root element.");

        if (packageId is not null)
        {
            var existingId = root.Element("packageId");
            if (existingId is not null)
            {
                existingId.Value = packageId;
            }
            else
            {
                var anchor = root.Element("author") ?? root.Element("name");
                var element = new XElement("packageId", packageId);
                if (anchor is not null)
                {
                    anchor.AddAfterSelf(element);
                }
                else
                {
                    root.AddFirst(element);
                }
            }
        }

        var supported = new XElement(
            "supportedVersions",
            table.Versions.Select(version => new XElement("li", version.Version)));

        var existing = root.Element("supportedVersions");
        if (existing is not null)
        {
            existing.ReplaceWith(supported);
        }
        else
        {
            var description = root.Element("description");
            if (description is not null)
            {
                description.AddBeforeSelf(supported);
            }
            else
            {
                root.Add(supported);
            }
        }

        return XmlIo.Save(document);
    }

    /// <summary>
    /// RimWorld's packageId rule: at most 60 letters, digits and periods, with at least one period,
    /// no leading, trailing or doubled period (for example Author.ModName).
    /// </summary>
    public static bool IsValidPackageId(string packageId) => PackageIdFormat().IsMatch(packageId);

    [GeneratedRegex(@"^(?=.{1,60}$)[A-Za-z0-9]+(\.[A-Za-z0-9]+)+$")]
    private static partial Regex PackageIdFormat();
}
