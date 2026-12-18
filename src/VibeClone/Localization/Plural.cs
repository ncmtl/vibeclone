using System.Globalization;

namespace VibeClone.Localization;

/// <summary>Singular and plural texts: two entries in Strings.resx, {0} being the number.</summary>
public static class Plural
{
    /// <summary>The singular or plural text for this number, filled in: "0 fichier" in French, "0 files" in English.</summary>
    public static string Format(int count, string one, string many) => string.Format(IsOne(count) ? one : many, count);

    /// <summary>Whether the number takes the singular: 1, and 0 in French.</summary>
    public static bool IsOne(int count) =>
        count == 1 || (count == 0 && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr");
}
