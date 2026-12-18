using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// How actions are shown in the preview grid: labels, colors (green copy to the destination, blue copy to the
/// source, red delete, grey otherwise), the ← ○ → buttons and their tooltips, the tint of a row.
/// </summary>
public static class CompareActionDisplay
{
    public static readonly Color CopyToRightColor = Color.Parse("#2E9E5B");
    public static readonly Color CopyToLeftColor = Color.Parse("#2F7FD8");
    public static readonly Color DeleteColor = Color.Parse("#D9534F");
    public static readonly Color NeutralColor = Color.Parse("#8A8A8A");

    /// <summary>Folder rows: a light grey tint, whatever their files' actions.</summary>
    public static readonly Color FolderTint = Color.Parse("#10808080");

    /// <summary>Opacity of a row's tint: translucent, so the row's stripe and pointer highlight show through.</summary>
    public const byte TintAlpha = 0x1C;

    /// <summary>The 3 buttons of a row, left to right.</summary>
    public static readonly ActionDirection[] Directions = [ActionDirection.ToLeft, ActionDirection.Skip, ActionDirection.ToRight];

    public static string LongLabel(SyncAction action) => action switch
    {
        SyncAction.CopyToRight => Strings.Action_CopyToDestination,
        SyncAction.CopyToLeft => Strings.Action_CopyToSource,
        SyncAction.DeleteLeft => Strings.Action_DeleteFromSource,
        SyncAction.DeleteRight => Strings.Action_DeleteFromDestination,
        SyncAction.Skip => Strings.Action_Skip,
        _ => Strings.Action_None,
    };

    /// <summary>Label of an empty folder's action: a copy creates the folder on the other side.</summary>
    public static string LongLabel(SyncAction action, bool folder) => (folder, action) switch
    {
        (true, SyncAction.CopyToRight) => Strings.Action_CreateInDestination,
        (true, SyncAction.CopyToLeft) => Strings.Action_CreateInSource,
        _ => LongLabel(action),
    };

    public static Color ActionColor(SyncAction action) => action switch
    {
        SyncAction.CopyToRight => CopyToRightColor,
        SyncAction.CopyToLeft => CopyToLeftColor,
        SyncAction.DeleteLeft or SyncAction.DeleteRight => DeleteColor,
        _ => NeutralColor,
    };

    public static string ButtonGlyph(ActionDirection direction) => direction switch
    {
        ActionDirection.ToLeft => "←",
        ActionDirection.ToRight => "→",
        _ => "○",
    };

    /// <summary>
    /// Color of a button from the actions it would give its files: their color when they all agree; a folder
    /// mixing copies and deletes gets the copy color (its tooltip gives the details).
    /// </summary>
    public static Color ButtonColor(IReadOnlyList<SyncAction> actions) =>
        ActionColor(actions.All(a => a == actions[0]) ? actions[0] : actions.First(a => a is not (SyncAction.DeleteLeft or SyncAction.DeleteRight)));

    /// <summary>
    /// Tooltip of a file's (or empty folder's) button: the action and the file's state, plus the default when it was
    /// changed.
    /// </summary>
    public static string FileButtonTip(CompareEntry file, SyncAction action, bool isSelected)
    {
        var state = CompareStateIcon.For(file)?.Tip ?? CompareStateIcon.Description(file.State);
        var tip = $"{LongLabel(action, file.IsFolder)}\n{state}";
        if (isSelected && file.IsOverridden)
            tip += "\n" + string.Format(Strings.Action_Changed, LongLabel(file.DefaultAction, file.IsFolder).ToLower(CultureInfo.CurrentUICulture));
        return tip;
    }

    /// <summary>Tooltip of a folder's button: what it does, then how many files get each action.</summary>
    public static string FolderButtonTip(ActionDirection direction, IEnumerable<SyncAction> actions)
    {
        var title = direction switch
        {
            ActionDirection.ToLeft => Strings.Action_FolderToLeft,
            ActionDirection.ToRight => Strings.Action_FolderToRight,
            _ => Strings.Action_FolderSkip,
        };
        var details = actions.GroupBy(a => a).Select(g => $"{g.Count()} × {LongLabel(g.Key).Trim('←', '→', ' ').ToLower(CultureInfo.CurrentUICulture)}");
        return $"{title}\n{string.Join("\n", details)}";
    }

    /// <summary>Menu item that puts back the default actions of a row.</summary>
    public static string ResetMenuHeader(bool isFolder) =>
        isFolder ? Strings.Action_ResetFolder : Strings.Action_Reset;

    /// <summary>
    /// Shown instead of the action buttons on an equal file or folder (all its files equal), and on one a run made
    /// equal.
    /// </summary>
    public const string EqualText = "=";

    /// <summary>Tooltip of a name struck through: the file or folder a run deleted from that side.</summary>
    public static string DeletedTip(bool left) => left ? Strings.Done_DeletedFromSource : Strings.Done_DeletedFromDestination;

    /// <summary>Tooltip of the "=" of a row a run made equal: what the run did to the file, or how many files of the folder it processed.</summary>
    public static string DoneTip(CompareEntry entry)
    {
        if (entry.Done is { } done)
            return done switch
            {
                SyncAction.CopyToRight => entry.IsFolder ? Strings.Done_CreatedInDestination : Strings.Done_CopiedToDestination,
                SyncAction.CopyToLeft => entry.IsFolder ? Strings.Done_CreatedInSource : Strings.Done_CopiedToSource,
                SyncAction.DeleteLeft => Strings.Done_DeletedFromSource,
                SyncAction.DeleteRight => Strings.Done_DeletedFromDestination,
                _ => Strings.Done_Processed,
            };
        var count = entry.Files().Count(f => f.Done is not null);
        return Plural.Format(count, Strings.Done_FolderOne, Strings.Done_FolderMany);
    }

    /// <summary>
    /// Tooltip of the progress bar of a slow transfer: "Transfert en cours : 45 % (630,0 Mo sur 1,4 Go)", with the
    /// number of files for a folded folder transferring several ("Transfert en cours : 2 fichiers, 45 % (…)").
    /// </summary>
    public static string TransferTip(CompareTransfer transfer)
    {
        var (percent, done, total) = (transfer.Fraction * 100, CompareFormat.Size(transfer.BytesDone), CompareFormat.Size(transfer.BytesTotal));
        return transfer.Files > 1
            ? string.Format(Strings.Transfer_Many, transfer.Files, percent, done, total)
            : string.Format(Strings.Transfer_One, percent, done, total);
    }

    /// <summary>Side the file is written to while transferred: the source for a copy to the source, otherwise the destination.</summary>
    public static CompareSide TransferSide(SyncAction action) => action == SyncAction.CopyToLeft ? CompareSide.Left : CompareSide.Right;

    /// <summary>
    /// Tint of a row: grey for a folder, none for an equal file (or one a run made equal), otherwise its action's
    /// color, translucent.
    /// </summary>
    public static Color? RowTint(CompareEntry entry)
    {
        if (entry.IsFolder) return FolderTint;
        if (entry.State == CompareState.Equal || entry.IsDone) return null;
        var color = ActionColor(entry.Action);
        return Color.FromArgb(TintAlpha, color.R, color.G, color.B);
    }
}
