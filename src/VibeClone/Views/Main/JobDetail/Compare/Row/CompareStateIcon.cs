using System.Linq;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>Kind of icon of the state column, which gives its color.</summary>
public enum CompareStateKind { Added, Missing, Modified, Conflict }

/// <summary>
/// Icon of the state column, between the source and the action: what differs between the two sides.
/// <c>+</c> only in the source, <c>−</c> only in the destination, <c>≠</c> modified (the newer date is in bold),
/// <c>⚠</c> conflict; in bidirectional mode, <c>×</c> deleted on one side since the last run. Equal files have none (the action column already says "="). A folder shows <c>+</c> / <c>−</c>
/// when it exists on one side only, otherwise <c>⚠</c> when it holds conflicts, otherwise nothing. A file or folder a
/// run made equal has none either, and conflicts a run resolved no longer count.
/// </summary>
public sealed record CompareStateIcon(string Glyph, CompareStateKind Kind, string Tip)
{
    public static CompareStateIcon? For(CompareEntry entry)
    {
        if (entry.IsDone) return null;
        if (entry.IsLeaf && SinceLastRun(entry) is { } changed) return changed;
        if (entry.IsFolder)
        {
            if (entry.OnLeft && !entry.OnRight) return new("+", CompareStateKind.Added, Strings.State_FolderOnlyInSource);
            if (entry.OnRight && !entry.OnLeft) return new("−", CompareStateKind.Missing, Strings.State_FolderOnlyInDestination);
            var conflicts = entry.Files().Count(f => f.State == CompareState.Conflict && f.Done is null);
            return conflicts == 0 ? null
                : new("⚠", CompareStateKind.Conflict, Plural.Format(conflicts, Strings.State_ConflictsOne, Strings.State_ConflictsMany));
        }
        return entry.State switch
        {
            CompareState.LeftOnly => new("+", CompareStateKind.Added, Description(entry.State)),
            CompareState.RightOnly => new("−", CompareStateKind.Missing, Description(entry.State)),
            CompareState.LeftNewer or CompareState.RightNewer => new("≠", CompareStateKind.Modified, Description(entry.State)),
            CompareState.Conflict => new("⚠", CompareStateKind.Conflict, Description(entry.State)),
            _ => null,
        };
    }

    /// <summary>
    /// Bidirectional mode, from what changed since the last run (<see cref="CompareEntry.Changed"/>): a file deleted on one
    /// side (<c>×</c>), modified on one side (<c>≠</c>), modified on one side and deleted on the other or on both sides
    /// (<c>⚠</c>: rclone keeps both versions); null
    /// otherwise (the state says it).
    /// </summary>
    private static CompareStateIcon? SinceLastRun(CompareEntry entry) => (entry.Changed, entry.State) switch
    {
        (ChangedSides.Right, CompareState.LeftOnly) => new("×", CompareStateKind.Missing, Strings.State_DeletedFromDestination),
        (ChangedSides.Left, CompareState.RightOnly) => new("×", CompareStateKind.Missing, Strings.State_DeletedFromSource),
        (ChangedSides.Both, CompareState.LeftOnly) => new("⚠", CompareStateKind.Conflict, Strings.State_ModifiedInSourceDeletedFromDestination),
        (ChangedSides.Both, CompareState.RightOnly) => new("⚠", CompareStateKind.Conflict, Strings.State_ModifiedInDestinationDeletedFromSource),
        (ChangedSides.Both, CompareState.Conflict) =>
            new("⚠", CompareStateKind.Conflict, Strings.State_ModifiedOnBothSides),
        (ChangedSides.Left, CompareState.LeftNewer or CompareState.RightNewer or CompareState.Conflict) =>
            new("≠", CompareStateKind.Modified, Strings.State_ModifiedInSource),
        (ChangedSides.Right, CompareState.LeftNewer or CompareState.RightNewer or CompareState.Conflict) =>
            new("≠", CompareStateKind.Modified, Strings.State_ModifiedInDestination),
        _ => null,
    };

    /// <summary>What a file's state means, for tooltips.</summary>
    public static string Description(CompareState state) => state switch
    {
        CompareState.LeftOnly => Strings.State_OnlyInSource,
        CompareState.RightOnly => Strings.State_OnlyInDestination,
        CompareState.LeftNewer => Strings.State_NewerInSource,
        CompareState.RightNewer => Strings.State_NewerInDestination,
        CompareState.Conflict => Strings.State_Conflict,
        _ => Strings.State_Equal,
    };
}
