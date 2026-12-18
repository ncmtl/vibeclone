using VibeClone.Localization;

namespace VibeClone.Tests.Localization;

public class PluralTests
{
    [Theory]
    [InlineData("fr", 0, "0 fichier")]
    [InlineData("fr-CA", 0, "0 fichier")]
    [InlineData("fr", 1, "1 fichier")]
    [InlineData("fr", 2, "2 fichiers")]
    [InlineData("en", 0, "0 files")]
    [InlineData("en", 1, "1 file")]
    [InlineData("en", 2, "2 files")]
    [InlineData("de", 0, "0 files")] // not translated: English
    public void Format_FollowsTheLanguage(string language, int count, string expected)
    {
        using var _ = TestLanguage.Use(language);

        Assert.Equal(expected, Plural.Format(count, Strings.History_FilesOne, Strings.History_FilesMany));
    }
}
