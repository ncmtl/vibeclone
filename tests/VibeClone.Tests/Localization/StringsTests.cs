using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using VibeClone.Localization;

namespace VibeClone.Tests.Localization;

/// <summary>
/// Every language has the same texts as Strings.resx (English), with the same placeholders: those of the application and
/// of VibeClone.Rclone.Cli and VibeClone.Rclone.Mock.
/// </summary>
public class StringsTests
{
    public static TheoryData<string> Translations => new(UiLanguage.All.Select(l => l.Code).Where(c => c != "en"));

    // Without falling back to English: a missing text must not go unnoticed
    private static Dictionary<string, string> Texts(string code)
    {
        var culture = code == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(code);
        var texts = new Dictionary<string, string>();
        foreach (var resources in new[] { Strings.ResourceManager, Rclone.Cli.Localization.Strings.ResourceManager,
            Rclone.Mock.Localization.Strings.ResourceManager })
        {
            var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
            Assert.NotNull(set);
            foreach (DictionaryEntry text in set) texts.Add((string)text.Key, (string)text.Value!);
        }
        return texts;
    }

    private static string Placeholders(string text) =>
        string.Join(" ", Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Distinct().Order());

    [Theory]
    [MemberData(nameof(Translations))]
    public void SameKeys(string code) => Assert.Equal(Texts("en").Keys.Order(), Texts(code).Keys.Order());

    [Theory]
    [MemberData(nameof(Translations))]
    public void SamePlaceholders(string code)
    {
        var translated = Texts(code);
        Assert.All(Texts("en"), t => Assert.Equal(Placeholders(t.Value), Placeholders(translated[t.Key])));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public void NoEmptyText_NoWindowsLineEnding(string code)
    {
        Assert.All(Texts(code), t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Value));
            Assert.DoesNotContain('\r', t.Value);
        });
    }

    [Theory]
    [InlineData("fr-CA", "Paramètres")]
    [InlineData("en-US", "Settings")]
    [InlineData("de-DE", "Settings")] // not translated
    public void SystemLanguage(string culture, string title)
    {
        using var _ = TestLanguage.Use(culture);

        Assert.Equal(title, Strings.Settings_Title);
    }
}
