using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// Cells of one side of a preview row (source or destination): the name (with the fold arrow of a folder and its
/// badge of differences, struck through once deleted by a run, a dash when missing), then the size and the date (a
/// folder's: the total and the latest of its files). The controls are built once and updated in place
/// (<see cref="Update"/>): a row scrolled out of the preview is reused for the entry scrolling in (see
/// CompareView.RealizeRows), building controls being what makes scrolling slow.
/// </summary>
public class CompareSideCells
{
    // Names in 13 (the theme's 14 makes rows taller), sizes and dates in 12
    private const double NameFontSize = 13;
    private const double DetailFontSize = 12;

    // Space before the dates, so they do not touch the resize handle on their column's left edge (same in the header, XAML)
    private const double DateIndent = 6;

    // Indent of a level of folders
    private const double DepthIndent = 18;

    private readonly bool _left;
    private readonly Action<CompareEntry> _folderToggled;
    // Entry shown, for the fold arrow
    private CompareEntry? _entry;

    // DockPanel (not StackPanel): the name, last child, takes the remaining space and is truncated
    // instead of overflowing onto the Size column.
    private readonly DockPanel _name = new() { VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
    // Before the name: the fold arrow of a folder (a button on the source side, a dimmed glyph on the other), an empty
    // space of the same width for a file, so names line up.
    private readonly Button? _foldButton;
    private readonly TextBlock? _foldGlyph;
    private readonly TextBlock _spacer;
    private readonly Border _badge;
    private readonly TextBlock _badgeText = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _nameText = new()
    {
        FontSize = NameFontSize, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(4, 0, 6, 0),
    };
    private readonly TextBlock _dash = new()
    {
        Text = "—", FontSize = NameFontSize, Opacity = 0.3,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(4, 0, 6, 0),
    };
    private readonly TextBlock _size = new()
    {
        FontSize = DetailFontSize, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Avalonia.Thickness(0, 0, 8, 0),
    };
    private readonly TextBlock _date = new()
    {
        FontSize = DetailFontSize, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Avalonia.Thickness(DateIndent, 0, 0, 0),
    };

    /// <summary>
    /// Cells of the <paramref name="side"/>, from <paramref name="firstColumn"/> (name, size, date);
    /// <paramref name="folderToggled"/> is called when the fold arrow of a folder is clicked (source side only).
    /// </summary>
    public CompareSideCells(CompareSide side, int firstColumn, Action<CompareEntry> folderToggled)
    {
        _left = side == CompareSide.Left;
        _folderToggled = folderToggled;
        if (_left)
        {
            _foldButton = new Button
            {
                Padding = new Avalonia.Thickness(4, 0), MinWidth = 0, MinHeight = 0, Height = CompareRow.ButtonHeight,
                Background = Brushes.Transparent, BorderThickness = new Avalonia.Thickness(0),
            };
            _foldButton.Click += (_, _) => { if (_entry is not null) _folderToggled(_entry); };
        }
        else
            _foldGlyph = new TextBlock { Width = 14, Opacity = 0.4, VerticalAlignment = VerticalAlignment.Center };
        _spacer = new TextBlock { Width = _left ? 22 : 14 };
        _badge = new Border { Classes = { "changesBadge" }, Child = _badgeText };
        DockPanel.SetDock(_badge, Dock.Right);

        Grid.SetColumn(_name, firstColumn);
        Grid.SetColumn(_size, firstColumn + 1);
        Grid.SetColumn(_date, firstColumn + 2);
    }

    /// <summary>
    /// Shows the entry's side in the row's grid: adds the cells it needs, removes the others, updates them.
    /// <paramref name="root"/> is the side's path, for the full path in the name's tooltip.
    /// </summary>
    public void Update(Grid grid, CompareEntry entry, string root)
    {
        _entry = entry;
        var side = _left ? CompareSide.Left : CompareSide.Right;
        var present = _left ? entry.OnLeft : entry.OnRight;

        _name.Margin = new Avalonia.Thickness(entry.Depth * DepthIndent + (_left ? 0 : 8), 0, 0, 0);
        var arrow = FoldArrow(entry);

        if (present)
        {
            ToolTip.SetTip(_name, JobDisplay.WrappablePathText(CompareFormat.FullPath(root, entry.RelativePath)));
            _name.Background = null;
            SetName(entry, deleted: false);
            // Folder with differences: their number in a badge after the name, once per row (on the source side, or
            // on the destination side for a folder missing from the source); the tooltip adds the size to transfer.
            if (!entry.IsLeaf && (_left || !entry.OnLeft) && CompareTotals.Changes(entry) is > 0 and var changes)
            {
                _badgeText.Text = changes.ToString();
                ToolTip.SetTip(_badge, CompareTotals.ChangesTip(entry));
                SetChildren(_name, arrow, _badge, _nameText);
            }
            else
                SetChildren(_name, arrow, _nameText);
        }
        else if (entry.IsDeletedFrom(side))
        {
            // Deleted by the run: the name stays, struck through and dimmed, to see what was deleted (no size, no date).
            SetName(entry, deleted: true);
            _name.Background = Brushes.Transparent;
            ToolTip.SetTip(_name, CompareActionDisplay.DeletedTip(_left));
            SetChildren(_name, arrow, _nameText);
        }
        else
        {
            // File or folder missing on this side: a discreet dash where its name would be, rather than an empty cell
            // (a folder keeps its fold arrow before it, the only place to fold it when it is missing from the source).
            // The tooltip is on the whole cell (transparent background: hit by the pointer), the dash being too thin to aim at.
            _name.Background = Brushes.Transparent;
            ToolTip.SetTip(_name, _left ? Strings.Preview_NotInSource : Strings.Preview_NotInDestination);
            SetChildren(_name, arrow, _dash);
        }
        SetShown(grid, _name, true);

        var hasDate = false;
        if (present && entry.IsFolder)
            hasDate = ShowFolderTotals(entry, side);
        else if (present)
        {
            ShowFileDetails(entry);
            hasDate = true;
        }
        SetShown(grid, _size, present);
        SetShown(grid, _date, hasDate);
    }

    /// <summary>The fold arrow of a folder, or the spacer of a file, with what it shows.</summary>
    private Control FoldArrow(CompareEntry entry)
    {
        if (!entry.IsFolder) return _spacer;
        var arrow = entry.IsExpanded ? "▾" : "▸";
        if (_foldButton is not null)
        {
            _foldButton.Content = arrow;
            return _foldButton;
        }
        _foldGlyph!.Text = arrow;
        return _foldGlyph;
    }

    /// <summary>Name of a file, or of a folder with a "/" and in semibold; struck through and dimmed once deleted.</summary>
    private void SetName(CompareEntry entry, bool deleted)
    {
        _nameText.Text = entry.IsFolder ? entry.Name + "/" : entry.Name;
        _nameText.FontWeight = entry.IsFolder ? FontWeight.SemiBold : FontWeight.Normal;
        _nameText.Opacity = deleted ? 0.45 : 1;
        _nameText.TextDecorations = deleted ? TextDecorations.Strikethrough : null;
    }

    /// <summary>Size and date of a file on that side; the date in bold on the newer side, until a run made both equal.</summary>
    private void ShowFileDetails(CompareEntry entry)
    {
        _size.Text = CompareFormat.Size(_left ? entry.LeftSize!.Value : entry.RightSize!.Value);
        _size.Opacity = 0.75;
        _size.FontStyle = FontStyle.Normal;
        ToolTip.SetTip(_size, null);

        var isNewer = entry.Done is null && (_left
            ? entry.State is CompareState.LeftNewer or CompareState.Conflict
            : entry.State is CompareState.RightNewer or CompareState.Conflict);
        var modified = (_left ? entry.LeftDate : entry.RightDate)!.Value;
        _date.Text = CompareFormat.ShortDate(modified, DateTime.Now);
        _date.Opacity = isNewer ? 1 : 0.75;
        _date.FontWeight = isNewer ? FontWeight.SemiBold : FontWeight.Normal;
        _date.FontStyle = FontStyle.Normal;
        ToolTip.SetTip(_date, CompareFormat.FullDate(modified));
    }

    /// <summary>
    /// Size and date cells of a folder: total size of its files on that side and the most recent one, dimmed and
    /// in italics so they are not read as the folder's own (they are what the size and date sorts use). A folder that
    /// is there without any file says "vide". Returns whether there is a date to show.
    /// </summary>
    private bool ShowFolderTotals(CompareEntry entry, CompareSide side)
    {
        var total = CompareTotals.Size(entry, side);
        _size.Text = total is { } bytes ? CompareFormat.Size(bytes) : CompareFormat.EmptyFolder;
        _size.Opacity = 0.5;
        _size.FontStyle = FontStyle.Italic;
        ToolTip.SetTip(_size, total is null ? Strings.Preview_FolderNoFile : Strings.Preview_FolderSize);

        if (CompareTotals.Date(entry, side) is not { } latest) return false;
        _date.Text = CompareFormat.ShortDate(latest, DateTime.Now);
        _date.Opacity = 0.5;
        _date.FontWeight = FontWeight.Normal;
        _date.FontStyle = FontStyle.Italic;
        ToolTip.SetTip(_date, string.Format(Strings.Preview_FolderDate, CompareFormat.FullDate(latest)));
        return true;
    }

    /// <summary>Puts a control in a panel, or takes it out; a control already where it should be is left alone.</summary>
    internal static void SetShown(Panel panel, Control control, bool shown)
    {
        var there = control.Parent == panel;
        if (shown && !there) panel.Children.Add(control);
        else if (!shown && there) panel.Children.Remove(control);
    }

    /// <summary>Gives a panel these children in this order; left alone when it already has them (the usual case).</summary>
    private static void SetChildren(Panel panel, params Control[] children)
    {
        if (SameChildren(panel.Children, children)) return;
        panel.Children.Clear();
        panel.Children.AddRange(children);
    }

    private static bool SameChildren(IList<Control> current, Control[] wanted)
    {
        if (current.Count != wanted.Length) return false;
        for (var i = 0; i < wanted.Length; i++)
            if (current[i] != wanted[i]) return false;
        return true;
    }
}
