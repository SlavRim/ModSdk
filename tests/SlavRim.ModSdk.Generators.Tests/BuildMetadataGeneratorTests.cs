using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using SlavRim.ModSdk.Generators;

namespace SlavRim.ModSdk.Generators.Tests;

public class BuildMetadataGeneratorTests
{
    private const string RootNamespace = "My.Mod";

    /// <summary>Runs the generator over <paramref name="sources"/>; returns its output (null when it added nothing) and the compiler's errors.</summary>
    private static (string? Generated, ImmutableArray<Diagnostic> Errors) Run(string? rootNamespace, params string[] sources) =>
        RunWith(rootNamespace is null ? [] : new() { ["build_property.RootNamespace"] = rootNamespace }, sources);

    private static (string? Generated, ImmutableArray<Diagnostic> Errors) RunWith(Dictionary<string, string> globalOptions, params string[] sources)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "TestMod",
            sources.Select(source => CSharpSyntaxTree.ParseText(source, parse)),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var options = new Options(globalOptions);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new BuildMetadataGenerator().AsSourceGenerator()], optionsProvider: options, parseOptions: parse);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);

        var generated = driver.GetRunResult().GeneratedTrees.SingleOrDefault()?.ToString();
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToImmutableArray();
        return (generated, errors);
    }

    [Fact]
    public void GeneratesTheClassInTheRootNamespace()
    {
        var (generated, errors) = Run(RootNamespace, "namespace My.Mod; public static class Uses { public static string S => BuildMetadata.Summary + BuildMetadata.PackageId; }");

        Assert.NotNull(generated);
        Assert.Contains("namespace My.Mod;", generated);
        Assert.DoesNotContain("$RootNamespace$", generated);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("namespace My.Mod; public static class BuildMetadata { public static string Version => \"\"; }")]
    [InlineData("namespace My.Mod.Util { internal static class BuildMetadata { } }")]
    [InlineData("namespace Other; public static partial class BuildMetadata { }")]
    [InlineData("public static class BuildMetadata { }")]
    [InlineData("namespace My.Mod; public struct BuildMetadata { }")]
    [InlineData("namespace My.Mod; public record BuildMetadata;")]
    [InlineData("namespace My . Mod; public sealed partial record BuildMetadata;")]
    public void KeepsTheProjectsOwnBuildMetadata(string source)
    {
        var (generated, errors) = Run(RootNamespace, source);

        Assert.Null(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void KeepsACopyOfTheOldExampleModFile()
    {
        var old = """
            namespace My.Mod;

            public static class BuildMetadata
            {
                public static string Version => Get(nameof(Version));

                private static string Get(string key) => key;
            }
            """;

        var (generated, errors) = Run(RootNamespace, old, "namespace My.Mod; static class Uses { static string S => BuildMetadata.Version; }");

        Assert.Null(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void GeneratesAlongsideAPartialClassThatExtendsIt()
    {
        var (generated, errors) = Run(RootNamespace,
            "namespace My.Mod { public static partial class BuildMetadata { public static string Extra => Version + \"!\"; } }");

        Assert.NotNull(generated);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("namespace My.Mod; // public static class BuildMetadata { }\npublic static class Other { }")]
    [InlineData("namespace My.Mod; public static class Other { const string S = \"class BuildMetadata\"; }")]
    [InlineData("namespace My.Mod;\n#if NEVER\npublic static class BuildMetadata { }\n#endif\npublic static class Other { }")]
    [InlineData("namespace My.Mod; public static class Outer { public static class BuildMetadata { } }")]
    [InlineData("namespace My.Mod; public static class BuildMetadataHelpers { }")]
    public void IgnoresWhatIsNotATopLevelBuildMetadataType(string source)
    {
        var (generated, errors) = Run(RootNamespace, source);

        Assert.NotNull(generated);
        Assert.Empty(errors);
    }

    [Fact]
    public void GeneratesNothingWithoutARootNamespace() =>
        Assert.Null(Run(null, "public static class Other { }").Generated);

    [Theory]
    [InlineData("false")]
    [InlineData(" False ")]
    public void GeneratesNothingWhenTurnedOff(string value) =>
        Assert.Null(RunWith(
            new() { ["build_property.RootNamespace"] = RootNamespace, ["build_property.GenerateBuildMetadataClass"] = value },
            "public static class Other { }").Generated);

    [Theory]
    [InlineData("")]
    [InlineData("true")]
    public void GeneratesWhenNotTurnedOff(string value) =>
        Assert.NotNull(RunWith(
            new() { ["build_property.RootNamespace"] = RootNamespace, ["build_property.GenerateBuildMetadataClass"] = value },
            "public static class Other { }").Generated);

    [Fact]
    public void TheTemplateIsEmbedded() =>
        Assert.NotNull(typeof(BuildMetadataGenerator).Assembly.GetManifestResourceStream("BuildMetadata.cs.in"));

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);

        private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
