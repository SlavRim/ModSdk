using System.Text;

namespace SlavRim.ModTool.Infrastructure;

public sealed class GeneratedFileWriter
{
    public GeneratedFileWriter(bool check)
    {
        Check = check;
    }

    public bool Check { get; }
    public List<string> Changed { get; } = new();
    public List<string> Stale { get; } = new();

    public void Write(string path, string content)
    {
        var normalized = XmlIo.Normalize(content);
        var current = File.Exists(path) ? XmlIo.Normalize(File.ReadAllText(path)) : null;

        if (string.Equals(current, normalized, StringComparison.Ordinal))
        {
            return;
        }

        if (Check)
        {
            Stale.Add(path);
            return;
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, normalized.Replace("\n", Environment.NewLine, StringComparison.Ordinal), new UTF8Encoding(false));
        Changed.Add(path);
    }
}
