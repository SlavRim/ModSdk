# Code analysis

The SDK adds code analyzers to every mod, from the same assembly as the `BuildMetadata`
source generator. Their warnings show in builds and in the IDE.

| ID | Severity | What it finds |
|---|---|---|
| [SRSDK001](#srsdk001-translation-key-literal) | Warning | A translation key written as a string instead of a member of the `Translations` class |

Turn a rule off, or change its severity, like any compiler warning: in `.editorconfig`
(`dotnet_diagnostic.SRSDK001.severity = none`), with `<NoWarn>$(NoWarn);SRSDK001</NoWarn>`
in the project, or for one place with `#pragma warning disable SRSDK001`.

The SDK also builds with `EnforceCodeStyleInBuild`, so the code style rules of the synced
`.editorconfig` (`IDE...` diagnostics, such as `IDE0007` for `var` or `IDE0011` for braces) are reported
as build warnings. Turn them off with `<EnforceCodeStyle>false</EnforceCodeStyle>` in the project, or
lower one rule's severity in `src/.editorconfig`.

## SRSDK001: translation key literal

Declare each translation key once, in a class named `Translations`, and use its members
everywhere else, so a key is never misspelt and is easy to find and rename:

```csharp
/// <summary>Translation keys used by the mod.</summary>
public static class Translations
{
    /// <summary>Vanilla key: the cell the vent faces must be free.</summary>
    public static TaggedString MustPlaceVentWithFreeSpaces => nameof(MustPlaceVentWithFreeSpaces).Translate();

    /// <summary>A key used with arguments: "{0} items".</summary>
    public const string ItemCount = nameof(ItemCount);
}

Messages.Message(Translations.MustPlaceVentWithFreeSpaces, MessageTypeDefOf.RejectInput);
var label = Translations.ItemCount.Translate(count.Named("COUNT"));
```

The rule warns about a key the compiler can work out on its own (a string literal, a
`const`, `nameof`, or a concatenation of those) passed to RimWorld's translation methods
(`Translate`, `TranslateSimple`, `TranslateWithBackup` and both its keys, `TryTranslate`,
`CanTranslate`, in `Verse.Translator` and `Verse.TranslatorFormattedStringExtensions`):

```csharp
"MyTranslationKey".Translate();             // SRSDK001
Translator.Translate("MyTranslationKey");   // SRSDK001
"MyTranslationKey".Translate(pawn.Named("PAWN")); // SRSDK001
```

It does not warn about:

- code inside a type named `Translations` (in any namespace, nested types and every
  `partial` part included), where the keys are declared;
- keys read from a member of `Translations` (`Translations.ItemCount.Translate(...)`);
- keys built at run time, such as `("Stat_" + def.defName).Translate()`;
- generated code.
