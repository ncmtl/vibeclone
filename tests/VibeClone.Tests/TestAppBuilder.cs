using Avalonia;
using Avalonia.Headless;
using VibeClone;
using VibeClone.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace VibeClone.Tests;

/// <summary>
/// Application used by the [AvaloniaFact] UI tests: the real App (theme, shared styles), without a screen.
/// </summary>
public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
