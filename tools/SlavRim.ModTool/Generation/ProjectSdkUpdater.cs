using System.Text;
using System.Text.RegularExpressions;

namespace SlavRim.ModTool.Generation;

/// <summary>
/// Switches the mod project from the plain .NET SDK to the mod SDK by rewriting the <c>Sdk</c> attribute of its
/// <c>&lt;Project&gt;</c> element in place, so the rest of the file keeps its formatting.
/// </summary>
public static partial class ProjectSdkUpdater
{
    public const string ModSdk = "SlavRim.ModSdk";
    private const string DotnetSdk = "Microsoft.NET.Sdk";

    public enum Result
    {
        /// <summary>The project already uses the mod SDK.</summary>
        AlreadyModSdk,

        /// <summary>The Microsoft.NET.Sdk reference was replaced with the mod SDK.</summary>
        Updated,

        /// <summary>The project uses neither SDK in its Sdk attribute (another SDK, or Sdk elements/imports); left alone.</summary>
        Unsupported,
    }

    public static Result Update(string projectFile)
    {
        var bytes = File.ReadAllBytes(projectFile);
        var hasBom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        var content = new UTF8Encoding(false).GetString(hasBom ? bytes[3..] : bytes);

        var (result, updated) = Rewrite(content);
        if (result == Result.Updated)
        {
            var output = new UTF8Encoding(hasBom).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(updated)).ToArray();
            File.WriteAllBytes(projectFile, output);
        }

        return result;
    }

    public static (Result Result, string Content) Rewrite(string content)
    {
        var match = SdkAttribute().Match(content);
        if (!match.Success)
        {
            return (Result.Unsupported, content);
        }

        var sdks = match.Groups["value"].Value.Split(';');
        if (sdks.Any(sdk => SdkName(sdk).Equals(ModSdk, StringComparison.OrdinalIgnoreCase)))
        {
            return (Result.AlreadyModSdk, content);
        }

        var replaced = false;
        for (var i = 0; i < sdks.Length; i++)
        {
            if (SdkName(sdks[i]).Equals(DotnetSdk, StringComparison.OrdinalIgnoreCase))
            {
                // A version pinned on the .NET SDK does not apply to the mod SDK; its version comes from global.json.
                var leading = sdks[i][..(sdks[i].Length - sdks[i].TrimStart().Length)];
                var trailing = sdks[i][sdks[i].TrimEnd().Length..];
                sdks[i] = leading + ModSdk + trailing;
                replaced = true;
            }
        }

        if (!replaced)
        {
            return (Result.Unsupported, content);
        }

        var value = match.Groups["value"];
        var updated = content[..value.Index] + string.Join(';', sdks) + content[(value.Index + value.Length)..];
        return (Result.Updated, updated);
    }

    private static string SdkName(string sdk) => sdk.Split('/')[0].Trim();

    // The Sdk attribute on the root <Project> start tag (after an optional XML declaration and comments).
    [GeneratedRegex("""<Project\b[^>]*?\sSdk\s*=\s*(?<quote>["'])(?<value>[^"']*)\k<quote>""")]
    private static partial Regex SdkAttribute();
}
