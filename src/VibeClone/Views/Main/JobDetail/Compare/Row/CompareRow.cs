using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// One row of the preview grid, for a file or a folder: name, size and date on each side (CompareSideCells), state icon, the ← ○ →
/// action buttons. Built in code (thousands of rows, only those on screen exist, see CompareView.RealizeRows).
/// Its controls are built once: <see cref="Render"/> updates them, and <see cref="Bind"/> gives the row another
/// entry, so a row scrolled out is reused for the one scrolling in rather than built again (building controls, the
/// buttons above all, is what made fast scrolling stutter).
/// The row's own background is the stripe and the pointer highlight (styles <c>Border.compareRow</c> in
/// CompareView.axaml); its child carries the action's tint on top.
/// </summary>
public class CompareRow : Border
{
    // Grid columns: name, size, date (source) | state | action | name, size, date (destination), see CompareColumnLayout
    public const int StateColumn = 3;
    public const int ActionColumn = 4;
    public const int RightNameColumn = 5;

    // Dense rows: 22 + 2 × 1 (padding) = CompareRowWindow.RowPitch (font sizes in CompareSideCells).
    // The buttons set MinHeight = 0, otherwise the theme's minimum button height wins (also the fold arrows).
    private const double ContentHeight = 22;
    internal const double ButtonHeight = 18;
    private const double StateFontSize = 15;
    // Progress bar of a slow transfer, under the names (they are centered in the 22 px of the row)
    private const double TransferBarHeight = 3;

    // Width of the "action changed" marker (✎) after the action buttons
    private const double MarkerWidth = 12;
    private const double ActionButtonWidth = 26;

    private static readonly Color ConflictColor = Color.Parse("#E0A100");
    private static readonly IBrush ConflictBrush = new SolidColorBrush(ConflictColor);
    private static readonly FontFamily RuleFont = new("Consolas, Menlo, monospace");

    // Roots of the full paths shown in the name tooltips
    private readonly string _source;
    private readonly string _destination;

    // The cells, built once (see Render): tint border > grid > sides, state, action
    private readonly Border _tint = new() { Padding = new Avalonia.Thickness(8, 1) };
    private readonly Grid _grid = new() { Height = ContentHeight };
    private readonly CompareSideCells _left;
    private readonly CompareSideCells _right;
    private readonly Border _stateCell;
    private readonly TextBlock _stateGlyph = new()
    {
        FontSize = StateFontSize, FontWeight = FontWeight.Bold,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    // Action column: the ← ○ → buttons between a spacer and the ✎ marker, or "=" (with a tooltip once done by a run)
    private readonly StackPanel _actionPanel = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly Button[] _buttons;
    private readonly TextBlock _marker = new() { Width = MarkerWidth, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _equalMark;
    private readonly Border _doneMark;
    // What the buttons show and act on (see ShowActionButtons); empty while the row shows "="
    private readonly bool[] _buttonSelected = new bool[3];
    private bool _rowHasSelection;
    private bool _showsButtons;
    private List<CompareEntry> _actionFiles = new();

    // Slow transfer of the file, and its bar in the cells (see SetTransfer)
    private CompareTransfer? _transfer;
    private CompareTransferBar? _transferBar;

    // "Reset to the default action" of the right-click menu, when the row's actions were changed (see ShowActionButtons)
    private MenuItem? _resetItem;

    private readonly Subject<CompareActionRequest> _actionsRequested = new();
    private readonly Subject<CompareEntry> _folderToggled = new();
    private readonly Subject<ExcludePattern> _excludeRequested = new();

    public CompareRow(CompareEntry entry, string source, string destination)
    {
        Entry = entry;
        _source = source;
        _destination = destination;
        Classes.Add("compareRow");
        Height = CompareRowWindow.RowPitch;
        VerticalAlignment = VerticalAlignment.Top;

        _tint.Child = _grid;
        // Source (left) and destination (right) sides: their names first, always there, in that order
        _left = new CompareSideCells(CompareSide.Left, 0, _folderToggled.OnNext);
        _right = new CompareSideCells(CompareSide.Right, RightNameColumn, _folderToggled.OnNext);

        // Transparent background: the tooltip shows anywhere in the cell, not only on the thin glyph.
        _stateCell = new Border { Background = Brushes.Transparent, Child = _stateGlyph };
        Grid.SetColumn(_stateCell, StateColumn);

        // The marker's place is kept on every row so the buttons stay aligned from row to row;
        // an empty place of the same width on the left keeps them centered.
        _actionPanel.Children.Add(new Border { Width = MarkerWidth });
        _buttons = CompareActionDisplay.Directions.Select(CreateActionButton).ToArray();
        _actionPanel.Children.AddRange(_buttons);
        _actionPanel.Children.Add(_marker);
        _equalMark = MarkText();
        _doneMark = new Border { Background = Brushes.Transparent, Width = 3 * ActionButtonWidth + 2 * MarkerWidth, Child = MarkText() };
        foreach (var center in new Control[] { _actionPanel, _equalMark, _doneMark })
        {
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(center, ActionColumn);
        }
    }

    // Styled as a Border: the styles Border.compareRow apply.
    protected override Type StyleKeyOverride => typeof(Border);

    public CompareEntry Entry { get; private set; }

    /// <summary>A run uses the chosen actions: only the selected button shows, nothing can be clicked (applied at the next Render).</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>"Exclure" offered in the right-click menu: always, but while a run goes (applied at the next Render).</summary>
    public bool CanExclude { get; set; } = true;

    /// <summary>A button (or the reset menu) asked for new actions; the view applies them, then redraws.</summary>
    public IObservable<CompareActionRequest> ActionsRequested => _actionsRequested;

    /// <summary>The fold arrow of a folder was clicked.</summary>
    public IObservable<CompareEntry> FolderToggled => _folderToggled;

    /// <summary>An exclusion was chosen in the right-click menu ("Exclure"): to add to the job's filters.</summary>
    public IObservable<ExcludePattern> ExcludeRequested => _excludeRequested;

    /// <summary>Grid of the row's cells (inside the border carrying the action's tint); null before the first Render.</summary>
    public Grid? CellGrid => (Child as Border)?.Child as Grid;

    /// <summary>
    /// Gives the row another entry (the row is reused as it scrolls out, see CompareView.RealizeRows), without any
    /// transfer bar; shown at the next <see cref="Render"/>.
    /// </summary>
    public void Bind(CompareEntry entry)
    {
        Entry = entry;
        SetTransfer(null);
    }

    /// <summary>Draws the row's cells from its entry: after a change of entry, actions, folding or columns.</summary>
    public void Render(CompareColumnLayout layout)
    {
        SetColumns(_grid, layout);
        _resetItem = null;

        // Source (left) and destination (right) sides
        _left.Update(_grid, Entry, _source);
        _right.Update(_grid, Entry, _destination);

        // Middle column: the action, chosen with 3 buttons ← ○ →
        var changedFiles = Entry.Files().Where(f => f.State != CompareState.Equal).ToList();
        // Equal, or made equal by a run: "=" (files and folders), with a tooltip saying what the run did. The
        // files already done no longer take the folder's buttons.
        Control center;
        if (changedFiles.Count == 0)
            center = _equalMark;
        else if (Entry.IsDone)
        {
            ToolTip.SetTip(_doneMark, CompareActionDisplay.DoneTip(Entry));
            center = _doneMark;
        }
        else
        {
            ShowActionButtons(changedFiles.Where(f => !f.IsDone).ToList() is { Count: > 0 } pending ? pending : changedFiles);
            center = _actionPanel;
        }
        _showsButtons = center == _actionPanel;
        if (!_showsButtons) _actionFiles = new();
        foreach (var control in new Control[] { _actionPanel, _equalMark, _doneMark })
            CompareSideCells.SetShown(_grid, control, control == center);

        ShowStateCell();
        // The bar of the row's transfer (SetTransfer before the first Render only records it)
        if (_transfer is not null && _transferBar is null) AddTransferBar(_grid);

        var tint = CompareActionDisplay.RowTint(Entry);
        _tint.Background = tint is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
        Child ??= _tint;
        ContextFlyout = CreateMenu();
    }

    // ------------------------------------------------------------------ Right-click menu

    /// <summary>
    /// Right-click anywhere on the row: "Reset to the default action" when its actions were changed, and "Exclude"
    /// with the exclusions offered for its file or folder (see <see cref="ExcludePattern.For"/>). No reset while the row
    /// is read-only (a run uses the plan, or the preview is bidirectional); no exclusion while a run goes
    /// (<see cref="CanExclude"/>), a bidirectional preview included. Null when there is nothing to offer.
    /// </summary>
    private MenuFlyout? CreateMenu()
    {
        var menu = new MenuFlyout();
        if (_resetItem is not null) menu.Items.Add(_resetItem);
        if (CanExclude && ExcludePattern.For(Entry.PlanPath) is { Count: > 0 } patterns)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            var exclude = new MenuItem { Header = CompareExcludeMenu.Header };
            foreach (var pattern in patterns) exclude.Items.Add(CreateExcludeItem(pattern));
            menu.Items.Add(exclude);
        }
        return menu.Items.Count > 0 ? menu : null;
    }

    /// <summary>An item of the "Exclure" submenu: what it excludes, then the rclone rule, dimmed.</summary>
    private MenuItem CreateExcludeItem(ExcludePattern pattern)
    {
        var item = new MenuItem
        {
            Tag = pattern,
            Header = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 16,
                Children =
                {
                    new TextBlock { Text = CompareExcludeMenu.Label(pattern) },
                    new TextBlock { Text = pattern.Rule, Opacity = 0.6, FontFamily = RuleFont },
                },
            },
        };
        ToolTip.SetTip(item, CompareExcludeMenu.Tip(pattern));
        item.Click += (_, _) => _excludeRequested.OnNext(pattern);
        return item;
    }

    /// <summary>
    /// Slow transfer of the file, or of the files of a folded folder, shown as a thin bar under the side written to
    /// (null: none).
    /// </summary>
    public CompareTransfer? Transfer => _transfer;

    /// <summary>The bar of a slow transfer, null when there is none (see <see cref="SetTransfer"/>).</summary>
    public CompareTransferBar? TransferBar => _transferBar;

    /// <summary>
    /// Shows, moves or removes the progress bar of the row's transfer (null: not transferred, or not slow). Only the
    /// bar changes: called on every progress report, it does not rebuild the row.
    /// </summary>
    public void SetTransfer(CompareTransfer? transfer)
    {
        if (transfer == _transfer) return;
        var sameAction = transfer?.Action == _transfer?.Action;
        _transfer = transfer;
        if (CellGrid is not { } grid) return;
        // Another action (a folder's next file copied the other way): another side and color, a new bar
        if (_transferBar is not null && (transfer is null || !sameAction))
        {
            grid.Children.Remove(_transferBar);
            _transferBar = null;
        }
        if (transfer is null) return;
        if (_transferBar is null)
            AddTransferBar(grid);
        else
            ShowTransfer(_transferBar, transfer);
    }

    /// <summary>Gives the cells the new column widths; the columns are kept, only their width changes (cheap during a drag).</summary>
    public void SetColumns(CompareColumnLayout layout)
    {
        if (CellGrid is { } grid) SetColumns(grid, layout);
    }

    /// <summary>Gives a grid the widths of a layout (also used for the header and the paths of the view).</summary>
    public static void SetColumns(Grid grid, CompareColumnLayout layout)
    {
        var definitions = new ColumnDefinitions(layout.Definitions);
        if (grid.ColumnDefinitions.Count != definitions.Count)
        {
            grid.ColumnDefinitions = definitions;
            return;
        }
        for (var i = 0; i < definitions.Count; i++)
            if (grid.ColumnDefinitions[i].Width != definitions[i].Width)
                grid.ColumnDefinitions[i].Width = definitions[i].Width;
    }

    // The other actions appear while the pointer is over the row.
    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        UpdateActionButtons(rowHovered: true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateActionButtons(rowHovered: false);
    }

    // ------------------------------------------------------------------ State and transfer cells

    /// <summary>State column, just before the action: + − ≠ ⚠ (see CompareStateIcon), none for an equal row.</summary>
    private void ShowStateCell()
    {
        var state = CompareStateIcon.For(Entry);
        CompareSideCells.SetShown(_grid, _stateCell, state is not null);
        if (state is null) return;

        // + − ≠ in the theme's text color (readable in light and dark), ⚠ in amber; a bit larger than the names,
        // these glyphs being thin. Folders: dimmed, the icon sums up what is below.
        _stateGlyph.Text = state.Glyph;
        _stateGlyph.Opacity = Entry.IsFolder ? 0.5 : state.Kind == CompareStateKind.Conflict ? 1 : 0.85;
        if (state.Kind == CompareStateKind.Conflict)
            _stateGlyph.Foreground = ConflictBrush;
        else
            _stateGlyph.ClearValue(TextBlock.ForegroundProperty);
        ToolTip.SetTip(_stateCell, state.Tip);
    }

    /// <summary>
    /// Thin bar at the bottom of the side written to (name, size and date), in the color of the action;
    /// added on top of the cells, which stay as they are.
    /// </summary>
    private void AddTransferBar(Grid grid)
    {
        var bar = new CompareTransferBar(CompareActionDisplay.ActionColor(_transfer!.Action))
        {
            Height = TransferBarHeight, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Avalonia.Thickness(4, 0, 8, 0),
            // Over the cells, which come and go behind it as the row is reused
            ZIndex = 1,
        };
        Grid.SetColumn(bar, CompareActionDisplay.TransferSide(_transfer.Action) == CompareSide.Left ? 0 : RightNameColumn);
        Grid.SetColumnSpan(bar, 3);
        ShowTransfer(bar, _transfer!);
        grid.Children.Add(bar);
        _transferBar = bar;
    }

    private static void ShowTransfer(CompareTransferBar bar, CompareTransfer transfer)
    {
        bar.Fraction = transfer.Fraction;
        ToolTip.SetTip(bar, CompareActionDisplay.TransferTip(transfer));
    }

    // ------------------------------------------------------------------ Action buttons

    /// <summary>One of the ← ○ → buttons; it acts on the files the row shows (see <see cref="ShowActionButtons"/>).</summary>
    private Button CreateActionButton(ActionDirection direction)
    {
        var button = new Button
        {
            Content = CompareActionDisplay.ButtonGlyph(direction),
            Width = ActionButtonWidth, Height = ButtonHeight, MinHeight = 0, MinWidth = 0, Padding = new Avalonia.Thickness(0), FontSize = 12,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new Avalonia.CornerRadius(4),
            BorderThickness = new Avalonia.Thickness(0),
        };
        button.Click += (_, _) => _actionsRequested.OnNext(new CompareActionRequest(_actionFiles, direction));
        return button;
    }

    /// <summary>
    /// The 3 buttons ← ○ → of the row. For a folder, they apply to all the changed files below it.
    /// The selected button is filled with the color of its action (red when it deletes); the others only show
    /// while the pointer is over the row (see CompareActionButtons).
    /// </summary>
    private void ShowActionButtons(List<CompareEntry> files)
    {
        _actionFiles = files;
        var selected = Entry.IsLeaf ? Entry.Direction : Entry.FolderDirection;
        _rowHasSelection = selected is not null;

        for (var i = 0; i < _buttons.Length; i++)
        {
            var direction = CompareActionDisplay.Directions[i];
            var button = _buttons[i];
            var actions = files.Select(f => f.ActionFor(direction)).ToList();
            var color = CompareActionDisplay.ButtonColor(actions);
            var isSelected = direction == selected;
            _buttonSelected[i] = isSelected;
            button.FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal;
            // Selected: filled with the action's color. The others: just the colored arrow, no border.
            button.Foreground = isSelected ? Brushes.White : new SolidColorBrush(color);
            button.Background = isSelected ? new SolidColorBrush(color) : Brushes.Transparent;
            ToolTip.SetTip(button, Entry.IsLeaf
                ? CompareActionDisplay.FileButtonTip(Entry, actions[0], isSelected)
                : CompareActionDisplay.FolderButtonTip(direction, actions));
        }
        // The row is redrawn after a click while the pointer is still over it: keep the choices shown.
        _showsButtons = true;
        UpdateActionButtons(IsPointerOver);

        // Changed action: marker, and a right-click to go back to the default.
        _marker.Text = Entry.IsOverridden ? "✎" : "";
        if (!IsReadOnly && files.Any(f => f.IsOverridden))
        {
            _resetItem = new MenuItem { Header = CompareActionDisplay.ResetMenuHeader(!Entry.IsLeaf) };
            _resetItem.Click += (_, _) => _actionsRequested.OnNext(new CompareActionRequest(files, Direction: null));
        }
    }

    /// <summary>
    /// Text in place of the action buttons: "=" of an equal file or folder, also shown once a run made the row equal
    /// (then in a border with a tooltip saying what the run did, shown anywhere in the cell).
    /// </summary>
    private static TextBlock MarkText() => new()
    {
        Text = CompareActionDisplay.EqualText, Opacity = 0.5, FontSize = 16,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Shows or hides the non-selected action buttons (hidden ones keep their place and ignore clicks).</summary>
    private void UpdateActionButtons(bool rowHovered)
    {
        if (!_showsButtons) return;
        for (var i = 0; i < _buttons.Length; i++)
        {
            // Read-only: shown as when the pointer is away, never clickable
            var opacity = CompareActionButtons.Opacity(_buttonSelected[i], _rowHasSelection, rowHovered && !IsReadOnly);
            _buttons[i].Opacity = opacity;
            _buttons[i].IsHitTestVisible = !IsReadOnly && CompareActionButtons.IsClickable(opacity);
        }
    }
}
