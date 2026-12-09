using System.Xml.Linq;
using SlavRim.ModTool.Infrastructure;
using SlavRim.ModTool.Models;

namespace SlavRim.ModTool.Generation;

public static class AboutUpdater
{
    public static string Update(string current, VersionTable table)
    {
        var document = XDocument.Parse(current);
        var root = document.Root
            ?? throw new InvalidOperationException("About.xml has no root element.");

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
}
