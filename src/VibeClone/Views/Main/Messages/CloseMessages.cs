using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;

namespace VibeClone.Views.Main.Messages;

/// <summary>Question asked when the window is closed while jobs run.</summary>
public static class CloseMessages
{
    public static string StopAndQuit => Strings.Close_StopAndQuit;
    public static string Continue => Strings.Close_Continue;

    /// <param name="names">Names of the running jobs, at least one.</param>
    public static (string Heading, string Message) JobsRunning(IReadOnlyList<string> names) =>
        (Plural.Format(names.Count, Strings.Close_HeadingOne, Strings.Close_HeadingMany),
            string.Format(names.Count == 1 ? Strings.Close_MessageOne : Strings.Close_MessageMany,
                string.Join("\n", names.Select(n => $"• {n}"))));
}
