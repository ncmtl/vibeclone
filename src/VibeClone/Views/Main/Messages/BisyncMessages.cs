using System.Collections.Generic;
using System.Linq;
using VibeClone.Localization;

namespace VibeClone.Views.Main.Messages;

/// <summary>Dialogs about bidirectional jobs (rclone bisync).</summary>
public static class BisyncMessages
{
    /// <summary>
    /// Exclusions removed from a bidirectional job that has already run (see JobDetail/BisyncExclusions): what its
    /// next run will do with the files they left out.
    /// </summary>
    public static (string Heading, string Message) ExclusionsRemoved(IReadOnlyList<string> removed)
    {
        var (heading, text) = removed.Count == 1
            ? (Strings.Bisync_ExclusionsRemovedHeadingOne, Strings.Bisync_ExclusionsRemovedOne)
            : (Strings.Bisync_ExclusionsRemovedHeadingMany, Strings.Bisync_ExclusionsRemovedMany);
        var what = string.Join(", ", removed.Select(r => string.Format(Strings.Common_Quoted, r)));
        return (heading, $"{string.Format(text, what)}\n\n{Strings.Bisync_ExclusionsRemovedDetails}");
    }
}
