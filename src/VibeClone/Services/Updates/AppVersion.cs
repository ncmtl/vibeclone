using System.Reflection;

namespace VibeClone.Services.Updates;

/// <summary>Version of the application, as set at build time (<c>-p:Version=1.2.0</c>, see tools/Publish.cs).</summary>
public static class AppVersion
{
    /// <summary>
    /// The version to show: <paramref name="informationalVersion"/> without the source revision the SDK appends after "+"
    /// ("1.2.0+3f2a…" → "1.2.0"); "?" if there is none.
    /// </summary>
    public static string Display(string? informationalVersion)
    {
        var text = informationalVersion?.Trim() ?? "";
        var plus = text.IndexOf('+');
        if (plus >= 0) text = text[..plus];
        return text.Length == 0 ? "?" : text;
    }

    /// <summary>Version of this application.</summary>
    public static string Current =>
        Display(typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
}
