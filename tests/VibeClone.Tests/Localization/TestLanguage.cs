using System.Globalization;
using System.Runtime.CompilerServices;

namespace VibeClone.Tests.Localization;

/// <summary>The tests check the French texts, whatever the language of the machine; <see cref="Use"/> for another one.</summary>
public static class TestLanguage
{
    [ModuleInitializer]
    internal static void French() =>
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("fr");

    /// <summary>Changes the language of the current test, until disposed.</summary>
    public static IDisposable Use(string code)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        return new Restore(previous);
    }

    private sealed class Restore(CultureInfo previous) : IDisposable
    {
        public void Dispose() => CultureInfo.CurrentUICulture = previous;
    }
}
