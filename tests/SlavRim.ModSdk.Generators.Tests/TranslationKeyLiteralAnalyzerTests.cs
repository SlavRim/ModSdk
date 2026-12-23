using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using SlavRim.ModSdk.Generators;

namespace SlavRim.ModSdk.Generators.Tests;

public class TranslationKeyLiteralAnalyzerTests
{
    /// <summary>The translation API of RimWorld's Assembly-CSharp, with the same signatures.</summary>
    private const string Verse = """
        namespace Verse
        {
            public struct TaggedString
            {
                public static implicit operator TaggedString(string str) => default;
                public static implicit operator string(TaggedString str) => "";
            }

            public struct NamedArgument
            {
                public static implicit operator NamedArgument(string arg) => default;
                public static implicit operator NamedArgument(int arg) => default;
            }

            public static class Translator
            {
                public static TaggedString Translate(this string key) => default;
                public static string Translate(this string key, params object[] args) => "";
                public static string TranslateSimple(this string key) => "";
                public static TaggedString TranslateWithBackup(this string key, TaggedString backupKey) => default;
                public static bool TryTranslate(this string key, out TaggedString result) { result = default; return false; }
                public static bool CanTranslate(this string key) => false;
            }

            public static class TranslatorFormattedStringExtensions
            {
                public static TaggedString Translate(this string key, NamedArgument arg1) => default;
                public static TaggedString Translate(this string key, NamedArgument arg1, NamedArgument arg2) => default;
                public static TaggedString Translate(this string key, params NamedArgument[] args) => default;
            }
        }
        """;

    private const string Usings = "using Verse; using static Verse.TranslatorFormattedStringExtensions;\n";

    /// <summary>Runs the analyzer over <paramref name="source"/>; returns its diagnostics, after checking the code compiles.</summary>
    private static ImmutableArray<Diagnostic> Analyze(string source, string header = "")
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "TestMod",
            [CSharpSyntaxTree.ParseText(Verse, parse), CSharpSyntaxTree.ParseText(header + Usings + source, parse, path: "Mod.cs")],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));

        return compilation
            .WithAnalyzers([new TranslationKeyLiteralAnalyzer()])
            .GetAnalyzerDiagnosticsAsync().Result
            .Sort((a, b) => a.Location.SourceSpan.Start.CompareTo(b.Location.SourceSpan.Start));
    }

    private static string Method(string body) => $$"""
        public static class Uses
        {
            private const int MyKey = 0;

            public static object M(int count, string name)
            {
                {{body}}
            }
        }
        """;

    [Theory]
    [InlineData("return \"MyKey\".Translate();")]
    [InlineData("return Translator.Translate(\"MyKey\");")]
    [InlineData("return \"MyKey\".Translate(count);")]
    [InlineData("return \"MyKey\".Translate(count, name);")]
    [InlineData("return \"MyKey\".Translate(count, name, 1);")]
    [InlineData("return TranslatorFormattedStringExtensions.Translate(\"MyKey\", name);")]
    [InlineData("return \"MyKey\".Translate(new object[] { count });")]
    [InlineData("return \"MyKey\".TranslateSimple();")]
    [InlineData("return \"MyKey\".CanTranslate();")]
    [InlineData("return \"MyKey\".TryTranslate(out var text);")]
    [InlineData("return (\"My\" + \"Key\").Translate();")]
    [InlineData("const string key = \"MyKey\"; return key.Translate();")]
    [InlineData("return nameof(MyKey).Translate();")]
    [InlineData("return Translator.Translate(key: \"MyKey\");")]
    public void WarnsAboutAConstantKey(string body)
    {
        var diagnostic = Assert.Single(Analyze(Method(body)));

        Assert.Equal(TranslationKeyLiteralAnalyzer.DiagnosticId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Translation key \"MyKey\" is a literal: declare it in the Translations class and use Translations.MyKey instead", diagnostic.GetMessage());
    }

    [Fact]
    public void PointsAtTheKey()
    {
        var diagnostic = Assert.Single(Analyze(Method("return \"MyKey\".Translate(count);")));

        Assert.Equal("\"MyKey\"", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public void WarnsAboutBothKeysOfTranslateWithBackup()
    {
        var diagnostics = Analyze(Method("return \"MyKey\".TranslateWithBackup(\"Backup\");"));

        Assert.Equal(["MyKey", "Backup"], diagnostics.Select(d => d.GetMessage().Split('"')[1]));
    }

    [Fact]
    public void NamesNoMemberForAKeyThatIsNotAnIdentifier()
    {
        var diagnostic = Assert.Single(Analyze(Method("return \"My.Key\".Translate();")));

        Assert.Equal("Translation key \"My.Key\" is a literal: declare it in the Translations class and use a member of it instead", diagnostic.GetMessage());
    }

    [Theory]
    [InlineData("return Translations.MyKey;")]
    [InlineData("return Translations.MyKey.ToString();")]
    [InlineData("return Translations.OtherKey.Translate();")]
    [InlineData("return Translations.OtherKey.Translate(count);")]
    [InlineData("return Translator.Translate(Translations.OtherKey);")]
    [InlineData("return (Translations.OtherKey + \"_Suffix\").Translate();")]
    [InlineData("return (\"Stat_\" + name).Translate();")]
    [InlineData("return $\"Stat_{name}\".Translate();")]
    [InlineData("return name.Translate(count);")]
    [InlineData("return name.TranslateWithBackup(name);")]
    [InlineData("return \"MyKey\".Length;")]
    [InlineData("return Other.Translate(\"MyKey\");")]
    public void IgnoresKeysThatAreNotConstantAndOtherMethods(string body)
    {
        var source = Method(body) + """

            public static class Translations
            {
                public static TaggedString MyKey => nameof(MyKey).Translate();

                public const string OtherKey = nameof(OtherKey);
            }

            public static class Other
            {
                public static string Translate(string key) => key;
            }
            """;

        Assert.Empty(Analyze(source));
    }

    [Fact]
    public void AllowsKeysInTheTranslationsClass()
    {
        var source = """
            namespace My.Mod
            {
                /// <summary>Translation keys used by the mod.</summary>
                public static partial class Translations
                {
                    public static TaggedString MustPlaceVentWithFreeSpaces => nameof(MustPlaceVentWithFreeSpaces).Translate();

                    public static TaggedString Count(int count) => "My.Count".Translate(count);

                    public static bool HasOptional => "Optional".CanTranslate();

                    private static readonly string Field = "Field".TranslateSimple();

                    public static class Nested
                    {
                        public static TaggedString Deep => Translator.Translate("Deep");
                    }
                }

                public static partial class Translations
                {
                    public static TaggedString OtherPart => "OtherPart".Translate();
                }
            }
            """;

        Assert.Empty(Analyze(source));
    }

    [Fact]
    public void WarnsInAClassWithAnotherName()
    {
        var source = """
            public static class TranslationKeys
            {
                public static TaggedString MyKey => nameof(MyKey).Translate();
            }
            """;

        Assert.Single(Analyze(source));
    }

    [Fact]
    public void IgnoresGeneratedCode()
    {
        Assert.Empty(Analyze(Method("return \"MyKey\".Translate();"), header: "// <auto-generated/>\n"));
    }
}
