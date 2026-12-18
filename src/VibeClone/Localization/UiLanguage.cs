using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VibeClone.Localization;

/// <summary>A language the user can choose in the settings: its culture name and its own name.</summary>
public sealed record UiLanguage(string Code, string Name)
{
    /// <summary>Setting value for the system's language (<see cref="Services.Settings.AppSettings.Language"/>).</summary>
    public const string Automatic = "";

    /// <summary>The languages with a Strings.&lt;code&gt;.resx file, and English (Strings.resx).</summary>
    public static IReadOnlyList<UiLanguage> All { get; } = [new("en", "English"), new("fr", "Français")];

    /// <summary>
    /// Makes the texts follow the language chosen in the settings. Automatic, or a language this version does not know:
    /// the system's language, or English when it is not translated. Called once, before any view is created: the views
    /// read their texts when they load.
    /// </summary>
    public static void Apply(string code)
    {
        if (All.FirstOrDefault(l => l.Code == code) is not { } language) return;
        var culture = CultureInfo.GetCultureInfo(language.Code);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
