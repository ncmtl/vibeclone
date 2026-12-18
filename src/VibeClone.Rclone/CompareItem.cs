using System;

namespace VibeClone.Rclone;

/// <summary>State of a file when comparing the source (left) and the destination (right).</summary>
public enum CompareState { Equal, LeftOnly, RightOnly, LeftNewer, RightNewer, Conflict }

/// <summary>
/// The sides where a file changed since the last bidirectional run (added, modified or deleted there), from the
/// listings "rclone bisync" kept of it (<see cref="SyncRequest.BisyncWorkDir"/>).
/// </summary>
[Flags]
public enum ChangedSides { None = 0, Left = 1, Right = 2, Both = Left | Right }

/// <summary>
/// One file of a comparison: its path below the source and destination roots ("Factures/2026/facture.pdf",
/// folders separated by "/"), its state, and its size and date on each side where it exists.
/// A path ending with "/" is a folder (<see cref="Folder"/>): only which sides it exists on (Equal: both), no size or
/// date; it tells that a folder exists even when it holds no file.
/// </summary>
public sealed record CompareItem(
    string Path,
    CompareState State,
    long? LeftSize = null,
    DateTime? LeftDate = null,
    long? RightSize = null,
    DateTime? RightDate = null)
{
    /// <summary>A folder (path ending with "/"), not a file.</summary>
    public bool IsFolder => Path.EndsWith('/');

    /// <summary>Exists in the source.</summary>
    public bool OnLeft => State != CompareState.RightOnly;

    /// <summary>Exists in the destination.</summary>
    public bool OnRight => State != CompareState.LeftOnly;

    /// <summary>
    /// Bidirectional mode: the sides where the file changed since the last run (see <see cref="ChangedSides"/>); null
    /// without that history (other modes, first run): the dates decide.
    /// </summary>
    public ChangedSides? Changed { get; init; }

    /// <summary>The folder <paramref name="path"/> ("Photos/2020", with or without the final "/"), on the sides it exists on (at least one).</summary>
    public static CompareItem Folder(string path, bool onLeft, bool onRight) => new(
        path.TrimEnd('/') + "/",
        onLeft && onRight ? CompareState.Equal : onLeft ? CompareState.LeftOnly : CompareState.RightOnly);
}
