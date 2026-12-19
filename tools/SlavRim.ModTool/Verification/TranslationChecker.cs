using System.Xml;
using System.Xml.Linq;

namespace SlavRim.ModTool.Verification;

/// <summary>
/// Compares the Keyed translation keys of each language against English, RimWorld's default language.
/// A language is the union of every <c>Languages/&lt;Language&gt;/Keyed/**/*.xml</c> under the given
/// <c>Languages</c> folders, which are the folders loaded together for one game version.
/// </summary>
public static class TranslationChecker
{
    public const string ReferenceLanguage = "English";

    /// <summary>How many keys a warning names before summarizing the rest.</summary>
    private const int MaxListedKeys = 10;

    /// <summary>Returns one warning per mismatch; empty when every language has exactly the English keys.</summary>
    /// <param name="languageRoots">The <c>Languages</c> folders loaded together; missing folders are skipped.</param>
    public static IReadOnlyList<string> Check(IEnumerable<string> languageRoots)
    {
        var warnings = new List<string>();
        var languages = Collect(languageRoots, warnings);
        if (languages.Count == 0)
        {
            return warnings;
        }

        var reference = languages.Keys.FirstOrDefault(name => string.Equals(name, ReferenceLanguage, StringComparison.OrdinalIgnoreCase));
        if (reference is null)
        {
            if (languages.Values.Any(keys => keys.Count > 0))
            {
                warnings.Add($"no {ReferenceLanguage} Keyed translations to compare {string.Join(", ", languages.Keys)} against");
            }

            return warnings;
        }

        var expected = languages[reference];
        foreach (var (language, keys) in languages)
        {
            if (language == reference)
            {
                continue;
            }

            if (keys.Count == 0)
            {
                if (expected.Count > 0)
                {
                    warnings.Add($"{language} has no Keyed translations ({reference} has {expected.Count} key(s))");
                }

                continue;
            }

            var missing = expected.Keys.Where(key => !keys.ContainsKey(key)).Order(StringComparer.Ordinal).ToList();
            if (missing.Count > 0)
            {
                warnings.Add($"{language} is missing {missing.Count} key(s) that {reference} has: {List(missing)}");
            }

            var extra = keys.Keys.Where(key => !expected.ContainsKey(key)).Order(StringComparer.Ordinal).ToList();
            if (extra.Count > 0)
            {
                warnings.Add($"{language} has {extra.Count} key(s) that {reference} does not: {List(extra)}");
            }
        }

        return warnings;
    }

    /// <summary>Language folder name → key → the file that defines it. Duplicate keys are reported.</summary>
    private static SortedDictionary<string, Dictionary<string, string>> Collect(IEnumerable<string> languageRoots, List<string> warnings)
    {
        var languages = new SortedDictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in languageRoots.Where(Directory.Exists))
        {
            foreach (var languageDir in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(languageDir);
                if (!languages.TryGetValue(name, out var keys))
                {
                    keys = new Dictionary<string, string>(StringComparer.Ordinal);
                    languages[name] = keys;
                }

                var keyed = Path.Combine(languageDir, "Keyed");
                if (!Directory.Exists(keyed))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(keyed, "*.xml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    var relative = Path.GetRelativePath(root, file);
                    foreach (var key in ReadKeys(file))
                    {
                        if (keys.TryGetValue(key, out var first))
                        {
                            warnings.Add($"{name} defines key '{key}' more than once ({first}, {relative})");
                        }
                        else
                        {
                            keys[key] = relative;
                        }
                    }
                }
            }
        }

        return languages;
    }

    /// <summary>The element names under <c>LanguageData</c>; nothing for a file that does not parse (verify reports those separately).</summary>
    private static IEnumerable<string> ReadKeys(string file)
    {
        try
        {
            return XDocument.Load(file).Root?.Elements().Select(element => element.Name.LocalName).ToList() ?? [];
        }
        catch (Exception exception) when (exception is XmlException or IOException)
        {
            return [];
        }
    }

    private static string List(IReadOnlyList<string> keys) =>
        keys.Count <= MaxListedKeys
            ? string.Join(", ", keys)
            : $"{string.Join(", ", keys.Take(MaxListedKeys))} and {keys.Count - MaxListedKeys} more";
}
