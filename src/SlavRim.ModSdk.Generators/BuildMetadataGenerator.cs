using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SlavRim.ModSdk.Generators;

/// <summary>
/// Adds the <c>BuildMetadata</c> class, which reads the build information the SDK embeds as
/// <c>AssemblyMetadata</c> attributes, to the project's RootNamespace (from <c>BuildMetadata.cs.in</c>).
/// </summary>
/// <remarks>
/// A project that declares a <c>BuildMetadata</c> type of its own, in any namespace and file (such as a copy
/// of ExampleMod's old <c>src/BuildMetadata.cs</c>), keeps it and gets no generated class, so it builds as
/// before. The exception is a <c>partial class BuildMetadata</c> in the RootNamespace: that adds members to
/// the generated class. Declarations are found by the compiler's parser, so comments, strings and disabled
/// <c>#if</c> code do not count. Nested types named <c>BuildMetadata</c> do not count either.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class BuildMetadataGenerator : IIncrementalGenerator
{
    public const string TypeName = "BuildMetadata";

    public const string HintName = "BuildMetadata.g.cs";

    private const string NamespacePlaceholder = "$RootNamespace$";

    private static readonly Lazy<string> Template = new(() =>
    {
        using var stream = typeof(BuildMetadataGenerator).Assembly.GetManifestResourceStream("BuildMetadata.cs.in")
            ?? throw new InvalidOperationException("BuildMetadata.cs.in is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // "" when the class is turned off (GenerateBuildMetadataClass=false) or the project has no RootNamespace.
        var rootNamespace = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.GenerateBuildMetadataClass", out var enabled)
                && enabled.Trim().Equals("false", StringComparison.OrdinalIgnoreCase)
                ? ""
                : options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var value) ? value.Trim() : "");

        // Each top-level BuildMetadata type the project declares: its namespace, and whether it is a partial class.
        var declarations = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is BaseTypeDeclarationSyntax type
                    && type.Identifier.ValueText == TypeName
                    && type.Parent is not BaseTypeDeclarationSyntax,
                static (syntax, _) => (Namespace: NamespaceOf(syntax.Node), PartialClass: IsPartialClass((BaseTypeDeclarationSyntax)syntax.Node)))
            .Collect();

        context.RegisterSourceOutput(rootNamespace.Combine(declarations), static (output, input) =>
        {
            var (rootNamespace, declared) = input;
            if (rootNamespace.Length == 0 || !ShouldGenerate(rootNamespace, declared))
            {
                return;
            }

            output.AddSource(HintName, SourceText.From(Template.Value.Replace(NamespacePlaceholder, rootNamespace), Encoding.UTF8));
        });
    }

    /// <summary>
    /// Whether to add the class, given the project's own BuildMetadata types: only when there are none but partial
    /// classes in the RootNamespace, which extend it.
    /// </summary>
    internal static bool ShouldGenerate(string rootNamespace, ImmutableArray<(string Namespace, bool PartialClass)> declared) =>
        declared.All(type => type.PartialClass && type.Namespace == rootNamespace);

    /// <summary>The namespace a top-level type is declared in, dotted (<c>""</c> for the global namespace).</summary>
    private static string NamespaceOf(SyntaxNode node) =>
        string.Join(".", node.Ancestors()
            .OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse()
            .Select(declaration => string.Concat(declaration.Name.ToString().Where(c => !char.IsWhiteSpace(c)))));

    private static bool IsPartialClass(BaseTypeDeclarationSyntax type) =>
        type is ClassDeclarationSyntax && type.Modifiers.Any(SyntaxKind.PartialKeyword);
}
