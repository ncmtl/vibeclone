using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Subjects;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>
/// Preview (simulated dry-run): source / destination comparison, with an editable action per file. Owns the
/// counters, the toolbar (search, filters), the header (sort, column widths) and the virtualized list of rows;
/// each row draws itself (CompareRow).
/// </summary>
public partial class CompareView : UserControl
{
    // The preview shown (null: none). It belongs to its job (see ComparePreview): the view only displays it.
    private ComparePreview? _preview;
    // Stand-ins while no preview is shown.
    private static readonly List<CompareEntry> NoRoots = new();
    private readonly CompareRunTracker _noRun = new();
    // A run uses the plan, or the preview is read-only (bidirectional): the actions cannot be changed.
    private bool _readOnly;
    // A run uses the plan (see SetReadOnly).
    private bool _running;
    // Virtualized list (see CompareRowWindow): the rows the filters show, in order, and the controls built for those
    // around the viewport only (built when they scroll in, dropped when they scroll out).
    private List<CompareEntry> _visibleRows = new();
    private readonly Dictionary<CompareEntry, CompareRow> _realizedRows = new();

    // Same columns for the header, the paths and every row: name, size, date | state | action | name, size, date
    // (the action column fits: marker + 3 buttons + marker, see CompareRow)
    private CompareColumnLayout _columnLayout = CompareColumnLayout.Default;
    // Column being resized with a header handle: pointer position and layout when the drag started.
    private (CompareColumn Column, double StartX, CompareColumnLayout StartLayout)? _columnDrag;

    // Order of the rows (header clicks); kept when another comparison is shown.
    private CompareSort _sort = CompareSort.Default;
    // Counter card whose files only are shown (null: all files); kept, like the search, for the next comparison.
    private CompareActionFilter? _actionFilter;

    // Comparison in progress (see ShowComparing): when it started, and the timer that updates its elapsed time.
    private DateTime _comparingSince;
    private readonly DispatcherTimer _comparingTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly Subject<CompareColumnLayout> _columnsResized = new();
    private readonly Subject<ExcludePattern> _excludeRequested = new();
    private readonly Subject<Unit> _cancelRequested = new();

    /// <summary>The user resized a column (raised once the drag ends, or on a double-click that resets it).</summary>
    public IObservable<CompareColumnLayout> ColumnsResized => _columnsResized;

    /// <summary>An exclusion was chosen with a right-click on a row: the parent adds it to the job, then calls <see cref="Exclude"/>.</summary>
    public IObservable<ExcludePattern> ExcludeRequested => _excludeRequested;

    /// <summary>The user clicked "Annuler" while rclone was comparing (see <see cref="ShowComparing"/>).</summary>
    public IObservable<Unit> CancelRequested => _cancelRequested;

    public CompareView()
    {
        InitializeComponent();
        ApplyColumnLayout(_columnLayout);
        AddColumnHandles();
        UpdateSortHeaders();
        _comparingTimer.Tick += (_, _) => UpdateComparing();
    }

    // Entries of the preview shown, and what it knows of its run.
    private List<CompareEntry> Roots => _preview?.Roots ?? NoRoots;
    private CompareRunTracker Run => _preview?.Tracker ?? _noRun;

    // ------------------------------------------------------------------ Public API

    /// <summary>Column widths to use (saved settings), for the grid shown now and the next ones.</summary>
    public void SetColumnLayout(CompareColumnLayout layout) => ApplyColumnLayout(layout);

    /// <summary>The preview shown (null: none).</summary>
    public ComparePreview? Preview => _preview;

    /// <summary>Shows no preview (the preview itself is left as it is).</summary>
    public void Clear()
    {
        _preview = null;
        _visibleRows = new();
        _realizedRows.Clear();
        pnlCompare.Children.Clear();
        pnlCompare.Height = 0;
        lblPreviewToRight.Text = lblPreviewToLeft.Text = lblPreviewDelete.Text = lblPreviewSkip.Text = lblPreviewSize.Text = "—";
        lblPreviewEmpty.IsVisible = true;
        lblCompareNoMatch.IsVisible = false;
        pnlCompareToolbar.IsVisible = pnlComparePaths.IsVisible = pnlCompareHeader.IsVisible = false;
        pnlReadOnlyNote.IsVisible = false;
        _comparingTimer.Stop();
        pnlComparing.IsVisible = false;
    }

    /// <summary>
    /// Shows that rclone is comparing the source and the destination (started at <paramref name="since"/>), in place
    /// of any preview, with the time elapsed; the next <see cref="Show(ComparePreview?)"/> or <see cref="Clear"/> ends it.
    /// </summary>
    public void ShowComparing(DateTime since)
    {
        Clear();
        _comparingSince = since;
        lblPreviewEmpty.IsVisible = false;
        pnlComparing.IsVisible = true;
        UpdateComparing();
        _comparingTimer.Start();
    }

    /// <summary>Whether the view shows that rclone is comparing (see <see cref="ShowComparing"/>).</summary>
    public bool IsComparing => pnlComparing.IsVisible;

    private void btnCancelComparing_Click(object? sender, RoutedEventArgs e) => _cancelRequested.OnNext(Unit.Default);

    private void UpdateComparing() => lblComparing.Text = CompareFormat.Comparing(DateTime.Now - _comparingSince);

    /// <summary>Shows a new comparison of the job's source and destination made by rclone (real or simulated), see <see cref="CompareTree"/>.</summary>
    public void Show(JobDefinition job, IEnumerable<CompareItem> items) => Show(new ComparePreview(job, items));

    /// <summary>Shows a new comparison tree of the job's source and destination, with the default action of every file for the job's mode.</summary>
    public void Show(JobDefinition job, IEnumerable<CompareEntry> tree) => Show(new ComparePreview(job, tree));

    /// <summary>
    /// Shows a job's preview as it is (actions chosen, files done), or none. Any size is fine, only the rows on screen
    /// are built.
    /// </summary>
    public void Show(ComparePreview? preview)
    {
        Clear();
        if (preview is null) return;

        _preview = preview;
        _readOnly = _running || preview.IsReadOnly;
        btnResetActions.IsEnabled = !_readOnly;
        pnlReadOnlyNote.IsVisible = preview.IsReadOnly;
        lblReadOnlyNote.Text = CompareFormat.ReadOnlyNote(preview.HasBisyncListings);
        _sort.Apply(preview.Roots);
        SetPath(lblComparePathLeft, preview.Source);
        SetPath(lblComparePathRight, preview.Destination);
        lblComparePathArrow.Text = JobDisplay.ModeArrow(preview.Mode);
        lblPreviewEmpty.IsVisible = false;
        pnlCompareToolbar.IsVisible = pnlComparePaths.IsVisible = pnlCompareHeader.IsVisible = true;

        scrCompare.Offset = default;
        RefreshRows();
        UpdateCompareCounters();
    }

    /// <summary>
    /// An exclusion was added to the job's filters: the preview shown drops what it leaves out (see
    /// <see cref="ComparePreview.Exclude"/>), the rows, folder totals and counters follow; the scroll position is kept.
    /// </summary>
    public void Exclude(ExcludePattern pattern)
    {
        if (_preview?.Exclude(pattern) != true) return;
        // The rows dropped go; the folder rows kept sum up fewer files, an emptied folder gets buttons of its own
        RefreshRows();
        RenderRealizedRows();
        UpdateCompareCounters();
    }

    /// <summary>What a run must do, as chosen in the preview shown (see <see cref="ComparePreview.Plan"/>); null without one.</summary>
    public IReadOnlyList<FileTransfer>? Plan() => _preview?.Plan();

    /// <summary>A run that followed the preview shown has ended (see <see cref="ComparePreview.EndRun"/>).</summary>
    public void EndRun(bool completed) => _preview?.EndRun(completed);

    /// <summary>A run stopped midway on the preview shown: the next one goes on with the files left (see <see cref="ComparePreview.CanResume"/>).</summary>
    public bool CanResume => _preview?.CanResume ?? false;

    /// <summary>
    /// While a run uses the plan, the actions can no longer be changed: the buttons only show the chosen action, the
    /// reset button is disabled. Folding, sorting, search and filters still work; the grid stays where the user
    /// scrolled it (see <see cref="MarkDone"/>). A bidirectional preview stays read-only after its run (see <see cref="ComparePreview.IsReadOnly"/>).
    /// </summary>
    public void SetReadOnly(bool readOnly)
    {
        // The preview may have seen its run start or end while another job was displayed
        var runChanged = _preview?.Tracker.SetRunning(readOnly) == true || _running != readOnly;
        _running = readOnly;
        var locked = readOnly || _preview?.IsReadOnly == true;
        if (runChanged || _readOnly != locked)
        {
            _readOnly = locked;
            btnResetActions.IsEnabled = !locked;
            foreach (var row in _realizedRows.Values)
            {
                row.IsReadOnly = locked;
                row.CanExclude = !readOnly;
                row.SetTransfer(null);
            }
            RenderRealizedRows();
        }
    }

    /// <summary>
    /// Marks the files a run processed ("=" instead of their action buttons, also on their folder once all its files
    /// are done). Paths not in the comparison are ignored. The marks stay until the next comparison. The grid does not
    /// scroll with them (see <see cref="CompareRunTracker"/>).
    /// </summary>
    public void MarkDone(IEnumerable<FileTransfer> files)
    {
        if (!Run.MarkDone(files)) return;
        // Folder rows sum up their files: redraw the rows built (the others are drawn when they scroll in)
        RenderRealizedRows();
        // The cards count what is left to do; with a card selected, the files done leave its list
        UpdateCompareCounters();
        if (_actionFilter is not null) RefreshRows();
    }

    /// <summary>
    /// Takes the files a run is transferring (each progress report): those in flight for
    /// <see cref="CompareTransfers.SlowAfter"/> or more show a progress bar on their row, the others none.
    /// </summary>
    public void ShowTransfers(IEnumerable<FileProgress> transferring, DateTime now)
    {
        Run.UpdateTransfers(transferring, now);
        foreach (var row in _realizedRows.Values) row.SetTransfer(Run.TransferOf(row.Entry));
    }

    /// <summary>Shows a source / destination path in full; a missing path is shown dimmed.</summary>
    private static void SetPath(TextBlock label, string path)
    {
        label.Text = JobDisplay.WrappablePathText(path);
        label.Opacity = string.IsNullOrWhiteSpace(path) ? 0.5 : 1;
        label.FontStyle = string.IsNullOrWhiteSpace(path) ? FontStyle.Italic : FontStyle.Normal;
    }

    // ------------------------------------------------------------------ Virtualized rows

    /// <summary>
    /// Recomputes the rows shown (filters, folding, order), sizes the grid for all of them, then builds those on
    /// screen. Rows already built are kept and moved, so the scroll position and the pointer highlight survive.
    /// </summary>
    private void RefreshRows()
    {
        var filter = CurrentFilter();
        _visibleRows = filter.VisibleRows(Roots);
        pnlCompare.Height = CompareRowWindow.ExtentHeight(_visibleRows.Count);

        // Nothing left to show: say why, rather than an empty grid.
        lblCompareNoMatch.IsVisible = Roots.Count > 0 && _visibleRows.Count == 0;
        lblCompareNoMatch.Text = filter.EmptyMessage;

        RealizeRows();
    }

    /// <summary>
    /// Builds the rows around the viewport and puts each at its place. The rows that left it are given to the entries
    /// that came in (see <see cref="CompareRow.Bind"/>): only their texts and colors change, nothing is built, so fast
    /// scrolling stays smooth. Rows left over are dropped.
    /// </summary>
    private void RealizeRows()
    {
        var (first, count) = CompareRowWindow.Range(scrCompare.Offset.Y, scrCompare.Viewport.Height, _visibleRows.Count);
        var wanted = _visibleRows.GetRange(first, count);

        var wantedSet = wanted.ToHashSet();
        var free = new Stack<CompareRow>();
        foreach (var (entry, row) in _realizedRows.Where(r => !wantedSet.Contains(r.Key)).ToList())
        {
            _realizedRows.Remove(entry);
            free.Push(row);
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var entry = wanted[i];
            if (!_realizedRows.TryGetValue(entry, out var row))
                row = free.TryPop(out var reused) ? ReuseRow(reused, entry) : CreateRow(entry);
            var index = first + i;
            row.Margin = new Avalonia.Thickness(0, CompareRowWindow.Top(index), 0, 0);
            // One row in two is striped, so the eye can follow a row from the source to the destination.
            row.Classes.Set("striped", index % 2 == 1);
        }

        foreach (var row in free) pnlCompare.Children.Remove(row);
    }

    /// <summary>Builds the row of an entry as it scrolls in, when no row left over can be reused; it tells the view when its buttons are used.</summary>
    private CompareRow CreateRow(CompareEntry entry)
    {
        var row = new CompareRow(entry, _preview!.Source, _preview.Destination);
        row.ActionsRequested.Subscribe(row_ActionsRequested);
        row.FolderToggled.Subscribe(row_FolderToggled);
        row.ExcludeRequested.Subscribe(_excludeRequested.OnNext);
        pnlCompare.Children.Add(row);
        return ReuseRow(row, entry);
    }

    /// <summary>Shows an entry in a row (new, or scrolled out of the viewport).</summary>
    private CompareRow ReuseRow(CompareRow row, CompareEntry entry)
    {
        row.Bind(entry);
        row.IsReadOnly = _readOnly;
        row.CanExclude = !_running;
        _realizedRows[entry] = row;
        row.SetTransfer(Run.TransferOf(entry));
        row.Render(_columnLayout);
        return row;
    }

    /// <summary>Redraws the rows built (actions or folding changed); the others are drawn when they scroll in.</summary>
    private void RenderRealizedRows()
    {
        foreach (var row in _realizedRows.Values) row.Render(_columnLayout);
    }

    private void row_ActionsRequested(CompareActionRequest request) =>
        SetActions(request.Files, request.Direction is { } direction ? f => f.ActionFor(direction) : f => f.DefaultAction);

    private void row_FolderToggled(CompareEntry folder)
    {
        folder.IsExpanded = !folder.IsExpanded;
        // Folded, the folder takes the bars of its files; open, it gives them back
        _realizedRows[folder].SetTransfer(Run.TransferOf(folder));
        _realizedRows[folder].Render(_columnLayout);
        RefreshRows();
    }

    private void SetActions(IEnumerable<CompareEntry> files, Func<CompareEntry, SyncAction> choose)
    {
        foreach (var file in files)
        {
            var action = choose(file);
            if (file.Allows(action)) file.Action = action;
        }
        // Folder rows sum up their files: redraw the rows built (the others are drawn when they scroll in)
        RenderRealizedRows();
        UpdateCompareCounters();
        // With a card selected, a file whose action changed may leave it (or join it).
        if (_actionFilter is not null) RefreshRows();
    }

    private CompareFilter CurrentFilter() => new(chkHideEqual.IsChecked == true, txtCompareSearch.Text ?? "", _actionFilter);

    /// <summary>Counter card of each action filter.</summary>
    private (Border Card, CompareActionFilter Filter)[] FilterCards() =>
    [
        (cardToRight, CompareActionFilter.ToRight),
        (cardToLeft, CompareActionFilter.ToLeft),
        (cardDelete, CompareActionFilter.Delete),
        (cardSkip, CompareActionFilter.Skip),
        (cardTransfer, CompareActionFilter.Transfer),
    ];

    /// <summary>Shows only the files of a counter card (null: all of them), and marks that card.</summary>
    private void SetActionFilter(CompareActionFilter? filter)
    {
        _actionFilter = filter;
        foreach (var (card, cardFilter) in FilterCards())
            card.Classes.Set("selected", cardFilter == filter);
        ApplySearch();
    }

    /// <summary>Unfolds the folders holding search results, then shows the matching rows.</summary>
    private void ApplySearch()
    {
        foreach (var folder in CurrentFilter().FoldersToExpand(Roots).Where(f => !f.IsExpanded).ToList())
        {
            folder.IsExpanded = true;
            if (_realizedRows.TryGetValue(folder, out var row)) row.Render(_columnLayout);
        }
        RefreshRows();
    }

    private void UpdateCompareCounters()
    {
        var counters = CompareTotals.Counters(Roots);
        lblPreviewToRight.Text = counters.ToRight.ToString();
        lblPreviewToLeft.Text = counters.ToLeft.ToString();
        lblPreviewDelete.Text = counters.Delete.ToString();
        lblPreviewSkip.Text = counters.Skip.ToString();
        lblPreviewSize.Text = CompareFormat.Size(counters.TransferSize);
    }

    // ------------------------------------------------------------------ Sorting

    /// <summary>Header of each sortable column: its title, column and side.</summary>
    private (TextBlock Label, string Title, CompareSortColumn Column, CompareSide Side)[] SortHeaders() =>
    [
        (lblSortLeftName, Strings.Config_Source, CompareSortColumn.Name, CompareSide.Left),
        (lblSortLeftSize, Strings.Preview_Size, CompareSortColumn.Size, CompareSide.Left),
        (lblSortLeftDate, Strings.Preview_Modified, CompareSortColumn.Date, CompareSide.Left),
        (lblSortRightName, Strings.Config_Destination, CompareSortColumn.Name, CompareSide.Right),
        (lblSortRightSize, Strings.Preview_Size, CompareSortColumn.Size, CompareSide.Right),
        (lblSortRightDate, Strings.Preview_Modified, CompareSortColumn.Date, CompareSide.Right),
    ];

    private void UpdateSortHeaders()
    {
        foreach (var (label, title, column, side) in SortHeaders())
            label.Text = _sort.HeaderText(title, column, side);
    }

    /// <summary>Sorts the tree and puts the rows in its order (rows already built are moved, not rebuilt).</summary>
    private void ApplySort(CompareSort sort)
    {
        _sort = sort;
        UpdateSortHeaders();
        _sort.Apply(Roots);
        RefreshRows();
    }

    // ------------------------------------------------------------------ Column widths

    /// <summary>
    /// Handles on the left edge of the size and date columns, on both sides. Dragging one to the left widens its
    /// column (the name columns give the space, so the handle follows the pointer); a double-click puts back the
    /// default width. Both sides change together (see CompareColumnLayout).
    /// </summary>
    private void AddColumnHandles()
    {
        foreach (var (gridColumn, column) in new[] { (1, CompareColumn.Size), (2, CompareColumn.Date), (CompareRow.RightNameColumn + 1, CompareColumn.Size), (CompareRow.RightNameColumn + 2, CompareColumn.Date) })
        {
            var handle = new Border
            {
                Width = 9, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, ZIndex = 1,
                // Centered on the column's edge, over the header's whole height (its padding included)
                Margin = new Avalonia.Thickness(-5, -6, 0, -6),
                Cursor = new Cursor(StandardCursorType.SizeWestEast),
                Child = new Border { Width = 1, Margin = new Avalonia.Thickness(0, 6), Background = new SolidColorBrush(Color.Parse("#40808080")) },
            };
            ToolTip.SetTip(handle, Strings.Preview_ResizeTip);
            handle.PointerPressed += (_, e) => columnHandle_PointerPressed(handle, column, e);
            handle.PointerMoved += (_, e) => columnHandle_PointerMoved(e);
            handle.PointerReleased += (_, _) => EndColumnDrag();
            handle.PointerCaptureLost += (_, _) => EndColumnDrag();
            Grid.SetColumn(handle, gridColumn);
            grdCompareHeader.Children.Add(handle);
        }
    }

    private void columnHandle_PointerPressed(Border handle, CompareColumn column, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            _columnDrag = null;
            var reset = _columnLayout.Reset(column);
            if (reset == _columnLayout) return;
            ApplyColumnLayout(reset);
            _columnsResized.OnNext(reset);
            return;
        }
        _columnDrag = (column, e.GetPosition(grdCompareHeader).X, _columnLayout);
        e.Pointer.Capture(handle);
    }

    private void columnHandle_PointerMoved(PointerEventArgs e)
    {
        if (_columnDrag is not { } drag) return;
        var widen = drag.StartX - e.GetPosition(grdCompareHeader).X;
        ApplyColumnLayout(drag.StartLayout.Resize(drag.Column, widen, grdCompareHeader.Bounds.Width));
    }

    private void EndColumnDrag()
    {
        if (_columnDrag is not { } drag) return;
        _columnDrag = null;
        if (_columnLayout != drag.StartLayout) _columnsResized.OnNext(_columnLayout);
    }

    private void ApplyColumnLayout(CompareColumnLayout layout)
    {
        _columnLayout = layout;
        CompareRow.SetColumns(grdCompareHeader, layout);
        CompareRow.SetColumns(pnlComparePaths, layout);
        foreach (var row in _realizedRows.Values) row.SetColumns(layout);
    }

    // ------------------------------------------------------------------ Events

    private void chkHideEqual_Changed(object? sender, RoutedEventArgs e)
    {
        if (pnlCompare is not null) ApplySearch();
    }

    private void cardFilter_Tapped(object? sender, TappedEventArgs e)
    {
        var filter = FilterCards().Single(c => c.Card == sender).Filter;
        SetActionFilter(filter == _actionFilter ? null : filter);
    }

    private void txtCompareSearch_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (pnlCompare is not null) ApplySearch();
    }

    private void sortHeader_Tapped(object? sender, TappedEventArgs e)
    {
        var header = SortHeaders().Single(h => h.Label == sender);
        ApplySort(_sort.Click(header.Column, header.Side));
    }

    private void btnExpandAll_Click(object? sender, RoutedEventArgs e) => SetAllExpanded(true);

    private void btnCollapseAll_Click(object? sender, RoutedEventArgs e) => SetAllExpanded(false);

    private void SetAllExpanded(bool expanded)
    {
        foreach (var folder in AllEntries(Roots).Where(e => e.IsFolder))
            folder.IsExpanded = expanded;
        RenderRealizedRows();
        RefreshRows();
    }

    /// <summary>Every entry of the tree, folded or not, depth first.</summary>
    private static IEnumerable<CompareEntry> AllEntries(IEnumerable<CompareEntry> entries) =>
        entries.SelectMany(e => AllEntries(e.Children).Prepend(e));

    private void scrCompare_ScrollChanged(object? sender, ScrollChangedEventArgs e) => RealizeRows();

    private void btnResetActions_Click(object? sender, RoutedEventArgs e) =>
        SetActions(Roots.SelectMany(r => r.Files()), f => f.DefaultAction);
}
