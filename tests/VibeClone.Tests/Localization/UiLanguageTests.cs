using System.Globalization;
using VibeClone.Localization;

namespace VibeClone.Tests.Localization;

public sealed class UiLanguageTests : IDisposable
{
    // Apply also changes the default of the other threads, where tests may be running: put back at once
    private readonly CultureInfo? _default = CultureInfo.DefaultThreadCurrentUICulture;
    private readonly IDisposable _language = TestLanguage.Use("fr");

    public void Dispose()
    {
        CultureInfo.DefaultThreadCurrentUICulture = _default;
        _language.Dispose();
    }

    [Fact]
    public void Apply_ChosenLanguage()
    {
        UiLanguage.Apply("en");

        Assert.Equal("Settings", Strings.Settings_Title);
    }

    [Theory]
    [InlineData(UiLanguage.Automatic)]
    [InlineData("xx")]
    public void Apply_AutomaticOrUnknown_SystemLanguageKept(string code)
    {
        UiLanguage.Apply(code);

        Assert.Equal("fr", CultureInfo.CurrentUICulture.Name);
    }
}
