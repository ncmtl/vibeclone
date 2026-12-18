using System.Globalization;
using System.Runtime.CompilerServices;

namespace VibeClone.Rclone.Mock.Tests.Localization;

internal static class TestLanguage
{
    /// <summary>The tests check the French texts, whatever the language of the machine.</summary>
    [ModuleInitializer]
    internal static void French() =>
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("fr");
}
