using SlavRim.ModTool.Verification;

namespace SlavRim.ModTool.Tests;

public class TranslationTests
{
    private static string Keyed(params string[] keys) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<LanguageData>\n  <!-- comment -->\n{string.Concat(keys.Select(key => $"  <{key}>text</{key}>\n"))}</LanguageData>";

    [Fact]
    public void Check_IsQuietWhenKeysMatch()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed("A", "B"));
        mod.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("B"));
        mod.Write("Assets/Languages/Russian/Keyed/Sub/More.xml", Keyed("A"));

        Assert.Empty(TranslationChecker.Check([mod.PathOf("Assets", "Languages")]));
    }

    [Fact]
    public void Check_ReportsMissingAndExtraKeys()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed("A", "B", "C"));
        mod.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("A", "Typo"));

        var warnings = TranslationChecker.Check([mod.PathOf("Assets", "Languages")]);

        Assert.Equal(2, warnings.Count);
        Assert.Equal("Russian is missing 2 key(s) that English has: B, C", warnings[0]);
        Assert.Equal("Russian has 1 key(s) that English does not: Typo", warnings[1]);
    }

    [Fact]
    public void Check_ReportsDuplicateKeys()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/One.xml", Keyed("A"));
        mod.Write("Assets/Languages/English/Keyed/Two.xml", Keyed("A"));

        var warning = Assert.Single(TranslationChecker.Check([mod.PathOf("Assets", "Languages")]));
        Assert.Contains("English defines key 'A' more than once", warning);
    }

    [Fact]
    public void Check_MergesLanguagesAcrossLoadedFolders()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed("A"));
        mod.Write("Assets/1.7/Languages/English/Keyed/Main.xml", Keyed("B"));
        mod.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("A", "B"));

        Assert.Empty(TranslationChecker.Check([mod.PathOf("Assets", "Languages"), mod.PathOf("Assets", "1.7", "Languages")]));
        Assert.Single(TranslationChecker.Check([mod.PathOf("Assets", "Languages")]));
    }

    [Fact]
    public void Check_ReportsLanguagesWithoutKeyedOrWithoutEnglish()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed("A"));
        mod.Write("Assets/Languages/German/DefInjected/ThingDef/Things.xml", "<LanguageData />");
        Assert.Equal("German has no Keyed translations (English has 1 key(s))", Assert.Single(TranslationChecker.Check([mod.PathOf("Assets", "Languages")])));

        using var other = new TestMod("1.7");
        other.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("A"));
        Assert.Contains("no English Keyed translations", Assert.Single(TranslationChecker.Check([other.PathOf("Assets", "Languages")])));
    }

    [Fact]
    public void Check_TruncatesLongKeyLists()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed(Enumerable.Range(0, 12).Select(index => $"K{index:00}").ToArray()));
        mod.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("K00"));

        var warning = Assert.Single(TranslationChecker.Check([mod.PathOf("Assets", "Languages")]));
        Assert.EndsWith("K01, K02, K03, K04, K05, K06, K07, K08, K09, K10 and 1 more", warning);
    }

    [Fact]
    public void Check_IgnoresMissingFoldersAndInvalidXml()
    {
        using var mod = new TestMod("1.7");
        mod.Write("Assets/Languages/English/Keyed/Main.xml", Keyed("A"));
        mod.Write("Assets/Languages/Russian/Keyed/Main.xml", Keyed("A"));
        mod.Write("Assets/Languages/Russian/Keyed/Broken.xml", "<LanguageData>");

        Assert.Empty(TranslationChecker.Check([mod.PathOf("Assets", "Languages"), mod.PathOf("nope")]));
    }
}
