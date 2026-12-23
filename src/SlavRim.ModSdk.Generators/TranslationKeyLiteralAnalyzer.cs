using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SlavRim.ModSdk.Generators;

/// <summary>
/// Warns when a translation key is written as a constant string (<c>"MyKey".Translate()</c>,
/// <c>Translator.Translate("MyKey")</c>, <c>"MyKey".CanTranslate()</c>, ...) outside the mod's dedicated
/// <c>Translations</c> class, which should declare every key once:
/// <code>
/// public static class Translations
/// {
///     public static TaggedString MyKey => nameof(MyKey).Translate();   // Translations.MyKey
///     public const string OtherKey = nameof(OtherKey);                   // Translations.OtherKey.Translate(arg)
/// }
/// </code>
/// </summary>
/// <remarks>
/// Covers the key parameters (<c>key</c>, <c>backupKey</c>) of the methods of <c>Verse.Translator</c> and
/// <c>Verse.TranslatorFormattedStringExtensions</c>. A key counts as constant when the compiler can evaluate it:
/// a literal, a <c>const</c>, <c>nameof</c>, or a concatenation of those. Keys built at run time
/// (<c>"Stat_" + def.defName</c>, <c>$"..."</c> with values) are left alone, as are keys read from a member of the
/// <c>Translations</c> class, any code inside a type named <c>Translations</c> (or nested in one) and generated code.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TranslationKeyLiteralAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "SRSDK001";

    /// <summary>The name of the class that declares the mod's translation keys.</summary>
    public const string TranslationsClassName = "Translations";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Use the Translations class instead of a translation key literal",
        messageFormat: "Translation key \"{0}\" is a literal: declare it in the Translations class and use {1} instead",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Declare each translation key once, as a member of the mod's Translations class "
            + "(public static TaggedString MyKey => nameof(MyKey).Translate();), and use that member instead "
            + "of passing the key as a string, so keys are not misspelt and are easy to find and rename.",
        helpLinkUri: "https://github.com/SlavRim/ModSdk/blob/main/docs/usage/code-analysis.md#srsdk001-translation-key-literal");

    private static readonly ImmutableHashSet<string> TranslatorTypes = ImmutableHashSet.Create(
        "Verse.Translator",
        "Verse.TranslatorFormattedStringExtensions");

    private static readonly ImmutableHashSet<string> KeyParameters = ImmutableHashSet.Create("key", "backupKey");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.ContainingType is not { } type
            || !TranslatorTypes.Contains(type.ToDisplayString())
            || IsInTranslationsClass(context.ContainingSymbol))
        {
            return;
        }

        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter is not { } parameter
                || !KeyParameters.Contains(parameter.Name)
                || argument.ArgumentKind != ArgumentKind.Explicit)
            {
                continue;
            }

            var value = SkipConversions(argument.Value);
            if (value.Type?.SpecialType != SpecialType.System_String
                || value.ConstantValue is not { HasValue: true, Value: string key }
                || ReadsTranslationsMember(value))
            {
                continue;
            }

            var member = SyntaxFacts.IsValidIdentifier(key) ? $"Translations.{key}" : "a member of it";
            context.ReportDiagnostic(Diagnostic.Create(Rule, value.Syntax.GetLocation(), key, member));
        }
    }

    /// <summary>The value under implicit conversions, such as <c>string</c> to <c>TaggedString</c> for <c>backupKey</c>.</summary>
    private static IOperation SkipConversions(IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    /// <summary>Whether the key comes from the Translations class, as <c>Translations.MyKey.Translate()</c> with <c>const string MyKey</c>.</summary>
    private static bool ReadsTranslationsMember(IOperation value) =>
        value.DescendantsAndSelf().OfType<IMemberReferenceOperation>().Any(reference => IsInTranslationsClass(reference.Member));

    private static bool IsInTranslationsClass(ISymbol? symbol)
    {
        for (var type = symbol as INamedTypeSymbol ?? symbol?.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.Name == TranslationsClassName)
            {
                return true;
            }
        }

        return false;
    }
}
