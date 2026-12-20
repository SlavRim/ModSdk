using System.Text.RegularExpressions;
using System.Xml.Linq;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static partial class AboutUpdater
{
    /// <summary>
    /// Sets supportedVersions from versions.json, packageId from the project's PackageId when
    /// <paramref name="packageId"/> is given, the description when <paramref name="description"/> is given,
    /// and url when <paramref name="url"/> is given.
    /// </summary>
    public static string Update(string current, VersionTable table, string? packageId = null, string? description = null, string? url = null)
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

        if (url is not null)
        {
            SetUrl(root, url);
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
            var descriptionElement = root.Element("description");
            if (descriptionElement is not null)
            {
                descriptionElement.AddBeforeSelf(supported);
            }
            else
            {
                root.Add(supported);
            }
        }

        if (description is not null)
        {
            SetDescription(root, description);
        }

        return XmlIo.Save(document);
    }

    /// <summary>Placed after packageId (or author, or name) when About.xml has no url yet.</summary>
    private static void SetUrl(XElement root, string url)
    {
        var existing = root.Element("url");
        if (existing is not null)
        {
            existing.Value = url;
            return;
        }

        var element = new XElement("url", url);
        var anchor = root.Element("packageId") ?? root.Element("author") ?? root.Element("name");
        if (anchor is not null)
        {
            anchor.AddAfterSelf(element);
        }
        else
        {
            root.AddFirst(element);
        }
    }

    /// <summary>Rich-text tags are kept readable in a CDATA section instead of being escaped.</summary>
    private static void SetDescription(XElement root, string description)
    {
        XNode content = description.IndexOfAny(['<', '>', '&']) >= 0 && !description.Contains("]]>", StringComparison.Ordinal)
            ? new XCData(description)
            : new XText(description);

        var existing = root.Element("description");
        if (existing is not null)
        {
            existing.ReplaceNodes(content);
        }
        else
        {
            root.Add(new XElement("description", content));
        }
    }

    /// <summary>
    /// RimWorld's packageId rule: at most 60 letters, digits and periods, with at least one period,
    /// no leading, trailing or doubled period (for example Author.ModName).
    /// </summary>
    public static bool IsValidPackageId(string packageId) => PackageIdFormat().IsMatch(packageId);

    [GeneratedRegex(@"^(?=.{1,60}$)[A-Za-z0-9]+(\.[A-Za-z0-9]+)+$")]
    private static partial Regex PackageIdFormat();
}
