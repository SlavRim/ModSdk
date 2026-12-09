using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SlavRim.ModTool.Infrastructure;

public static class XmlIo
{
    private static readonly XmlWriterSettings Settings = new()
    {
        Indent = true,
        IndentChars = "\t",
        NewLineChars = "\n",
        NewLineHandling = NewLineHandling.Replace,
        OmitXmlDeclaration = false,
        Encoding = new UTF8Encoding(false),
    };

    public static string Save(XDocument document)
    {
        using var text = new Utf8StringWriter();
        using (var writer = XmlWriter.Create(text, Settings))
        {
            document.Save(writer);
        }

        var result = text.ToString();
        return result.EndsWith('\n') ? result : result + "\n";
    }

    public static string Normalize(string content) =>
        content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    public static XDocument ParseFile(string path) =>
        XDocument.Parse(File.ReadAllText(path), LoadOptions.None);

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
