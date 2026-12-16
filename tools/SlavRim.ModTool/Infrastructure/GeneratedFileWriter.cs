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
        var raw = File.Exists(path) ? File.ReadAllText(path) : null;
        var current = raw is null ? null : XmlIo.Normalize(raw);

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

        // Keep an existing file's line endings so regenerating on another OS does not rewrite every line.
        var newLine = raw is null ? Environment.NewLine : raw.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        File.WriteAllText(path, normalized.Replace("\n", newLine, StringComparison.Ordinal), new UTF8Encoding(false));
        Changed.Add(path);
    }
}
