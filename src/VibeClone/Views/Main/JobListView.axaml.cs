using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive;
using System.Reactive.Subjects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Views.Main;

/// <summary>Sidebar: job list, search, creation and "run all".</summary>
public partial class JobListView : UserControl
{
    private readonly Subject<BackupJob?> _jobSelected = new();
    private readonly Subject<Unit> _newJobRequested = new();
    private readonly Subject<Unit> _runAllRequested = new();
    private readonly Subject<Unit> _settingsRequested = new();
    private readonly Subject<Unit> _updateRequested = new();
    private readonly Subject<IReadOnlyList<BackupJob>> _jobsReordered = new();

    /// <summary>The selected job changed (null if none).</summary>
    public IObservable<BackupJob?> JobSelected => _jobSelected;

    /// <summary>The user clicked "+ Nouveau".</summary>
    public IObservable<Unit> NewJobRequested => _newJobRequested;

    /// <summary>The user clicked "Run all jobs".</summary>
    public IObservable<Unit> RunAllRequested => _runAllRequested;

    /// <summary>The user clicked the settings button.</summary>
    public IObservable<Unit> SettingsRequested => _settingsRequested;

    /// <summary>The user clicked the update button (shown once a version was found): install it now.</summary>
    public IObservable<Unit> UpdateRequested => _updateRequested;

    /// <summary>The user moved a job in the list: all the jobs, in their new order.</summary>
    public IObservable<IReadOnlyList<BackupJob>> JobsReordered => _jobsReordered;

    /// <summary>True while an item is taken out of the list and put back: its selection changes are not reported.</summary>
    private bool _moving;

    /// <summary>
    /// The job pressed with the left button: where (relative to the list), how far below its top, and whether it is
    /// being dragged.
    /// </summary>
    private (ListBoxItem Item, Point Start, double GrabOffset, bool Dragging)? _drag;

    public JobListView()
    {
        InitializeComponent();
        UpdateSummary();
        // Tunnel: the list handles the arrows (selection) and the presses on its items (selection) itself.
        lstJobs.AddHandler(KeyDownEvent, lstJobs_KeyDown, RoutingStrategies.Tunnel);
        lstJobs.AddHandler(PointerPressedEvent, lstJobs_PointerPressed, RoutingStrategies.Tunnel);
        lstJobs.AddHandler(PointerMovedEvent, lstJobs_PointerMoved, RoutingStrategies.Tunnel);
        lstJobs.AddHandler(PointerReleasedEvent, lstJobs_PointerReleased, RoutingStrategies.Tunnel);
        lstJobs.AddHandler(PointerCaptureLostEvent, lstJobs_PointerCaptureLost, RoutingStrategies.Tunnel | RoutingStrategies.Direct);
    }

    public BackupJob? SelectedJob => (lstJobs.SelectedItem as ListBoxItem)?.Tag as BackupJob;

    private IEnumerable<BackupJob> Jobs => lstJobs.Items.OfType<ListBoxItem>().Select(i => (BackupJob)i.Tag!);

    private List<ListBoxItem> JobItems => lstJobs.Items.OfType<ListBoxItem>().ToList();

    // ------------------------------------------------------------------ Public API

    public void AddJob(BackupJob job, bool select = false)
    {
        var item = new ListBoxItem { Tag = job, Padding = new Avalonia.Thickness(10, 8) };
        item.ContextFlyout = CreateMoveMenu(item);
        RefreshJobItem(item);
        lstJobs.Items.Add(item);
        if (select) lstJobs.SelectedItem = item;
        UpdateSummary();
    }

    public void RemoveJob(BackupJob job)
    {
        var item = FindItem(job);
        if (item is null) return;
        lstJobs.Items.Remove(item);
        if (lstJobs.SelectedItem is null && lstJobs.ItemCount > 0) lstJobs.SelectedIndex = 0;
        UpdateSummary();
    }

    public void SelectFirst()
    {
        if (lstJobs.ItemCount > 0) lstJobs.SelectedIndex = 0;
    }

    /// <summary>Redraws the job's item (name, status, progress) and the summary.</summary>
    public void RefreshJob(BackupJob job)
    {
        var item = FindItem(job);
        if (item is not null) RefreshJobItem(item);
        UpdateSummary();
    }

    public void ClearSelection() => lstJobs.SelectedItem = null;

    /// <summary>Highlights the "Settings" button while the settings are shown.</summary>
    public void SetSettingsActive(bool active) => btnSettings.Classes.Set("accent", active);

    /// <summary>Shows the update button (version available or ready to install), or hides it (null).</summary>
    public void SetUpdateButton(UpdateButtonDisplay? display)
    {
        btnUpdate.IsVisible = display is not null;
        if (display is null) return;
        btnUpdate.Content = display.Text;
        ToolTip.SetTip(btnUpdate, display.Tip);
    }

    /// <summary>Shows the application version at the bottom left, on the rclone status line, the full text in its tooltip.</summary>
    public void SetVersion(string version)
    {
        lblVersion.Text = UpdateDisplay.ShortVersionText(version);
        ToolTip.SetTip(lblVersion, UpdateDisplay.VersionText(version));
    }

    /// <summary>Shows (or hides) the note saying rclone is simulated, above its status.</summary>
    public void SetMockNote(bool isMock)
    {
        pnlMockNote.IsVisible = isMock;
        lblMockNote.Text = RcloneDisplay.MockNote;
        ToolTip.SetTip(pnlMockNote, RcloneDisplay.MockTip);
    }

    /// <summary>Shows the rclone status under the job list (null: check in progress).</summary>
    public void SetRcloneStatus(RcloneInfo? info)
    {
        lblRclone.Text = RcloneDisplay.Summary(info);
        ToolTip.SetTip(lblRclone, info?.Path);
        var problem = info is { IsReady: false };
        if (problem) lblRclone.Foreground = Brushes.IndianRed;
        else lblRclone.ClearValue(TextBlock.ForegroundProperty);
        lblRclone.Opacity = problem ? 1 : 0.65;
    }

    // ------------------------------------------------------------------ Display

    private static void RefreshJobItem(ListBoxItem item) => item.Content = JobItemContent((BackupJob)item.Tag!);

    /// <summary>What an item of the list shows: status dot, name, mode and status, progress while running.</summary>
    private static Grid JobItemContent(BackupJob job)
    {
        var dot = new Ellipse
        {
            Width = 10, Height = 10, Margin = new Avalonia.Thickness(0, 5, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Fill = new SolidColorBrush(JobDisplay.StatusColor(job.RunState.Status)),
        };

        var name = new TextBlock { Text = job.Definition.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var subtitle = new TextBlock
        {
            Text = $"{JobDisplay.ModeLabel(job.Definition.Mode)} · {JobDisplay.StatusText(job.RunState)}",
            FontSize = 12, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(name);
        texts.Children.Add(subtitle);
        if (job.RunState.Status == JobStatus.Running)
            texts.Children.Add(new ProgressBar { Value = job.RunState.Progress, Height = 3, MinHeight = 3, Margin = new Avalonia.Thickness(0, 4, 0, 0) });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(dot);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        return grid;
    }

    private ListBoxItem? FindItem(BackupJob job) =>
        lstJobs.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag == job);

    private void UpdateSummary()
    {
        lblSummary.Text = JobDisplay.ListSummary(lstJobs.ItemCount, Jobs.Count(j => j.RunState.Status == JobStatus.Running));
    }

    // ------------------------------------------------------------------ Reordering

    /// <summary>Right-click menu of a job: move it up, down, to the top or the bottom (disabled where it cannot go).</summary>
    private MenuFlyout CreateMoveMenu(ListBoxItem item)
    {
        var up = new MenuItem { Header = MenuHeader(JobDisplay.MoveUpMenu, JobDisplay.MoveUpShortcut) };
        var down = new MenuItem { Header = MenuHeader(JobDisplay.MoveDownMenu, JobDisplay.MoveDownShortcut) };
        var top = new MenuItem { Header = JobDisplay.MoveTopMenu };
        var bottom = new MenuItem { Header = JobDisplay.MoveBottomMenu };
        up.Click += (_, _) => MoveJob(item, MoveUpTarget(item));
        down.Click += (_, _) => MoveJob(item, MoveDownTarget(item));
        top.Click += (_, _) => MoveJob(item, JobListOrder.Top(IndexOf(item)));
        bottom.Click += (_, _) => MoveJob(item, JobListOrder.Bottom(lstJobs.ItemCount, IndexOf(item)));

        var menu = new MenuFlyout { Items = { up, down, new Separator(), top, bottom } };
        menu.Opening += (_, _) =>
        {
            var index = IndexOf(item);
            up.IsEnabled = MoveUpTarget(item) is not null;
            down.IsEnabled = MoveDownTarget(item) is not null;
            top.IsEnabled = JobListOrder.Top(index) is not null;
            bottom.IsEnabled = JobListOrder.Bottom(lstJobs.ItemCount, index) is not null;
        };
        return menu;
    }

    /// <summary>A menu text with its shortcut, dimmed, on the right (InputGesture would write the key names in English).</summary>
    private static Grid MenuHeader(string text, string shortcut)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 24, MinWidth = 160 };
        grid.Children.Add(new TextBlock { Text = text });
        var key = new TextBlock { Text = shortcut, Opacity = 0.6 };
        Grid.SetColumn(key, 1);
        grid.Children.Add(key);
        return grid;
    }

    private int IndexOf(ListBoxItem item) => lstJobs.Items.IndexOf(item);

    private List<bool> Visibility => JobItems.Select(i => i.IsVisible).ToList();

    private int? MoveUpTarget(ListBoxItem item) => JobListOrder.Up(Visibility, IndexOf(item));

    private int? MoveDownTarget(ListBoxItem item) => JobListOrder.Down(Visibility, IndexOf(item));

    /// <summary>
    /// Moves the job of <paramref name="item"/> to index <paramref name="to"/> (nothing if null), keeping the selected
    /// job selected and the focus on the moved job, and reports the new order. The items stay where they are, the jobs
    /// change items: an item taken out of the list and put back is only shown again at the next layout, and loses the
    /// focus. The right-click menus follow, as they act on their item's position.
    /// <paramref name="focusMethod"/>: how the move was made, so the focus frame only shows after a keyboard move.
    /// </summary>
    private void MoveJob(ListBoxItem item, int? to, NavigationMethod focusMethod = NavigationMethod.Unspecified)
    {
        var from = IndexOf(item);
        if (to is not { } index || index == from) return;
        var items = JobItems;
        var hadFocus = item.IsKeyboardFocusWithin;
        var selectedJob = SelectedJob;
        var jobs = items.Select(i => (Job: i.Tag, i.IsVisible)).ToList();
        var moved = jobs[from];
        jobs.RemoveAt(from);
        jobs.Insert(index, moved);

        _moving = true;
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                items[i].Tag = jobs[i].Job;
                items[i].IsVisible = jobs[i].IsVisible;
                RefreshJobItem(items[i]);
            }
            lstJobs.SelectedItem = selectedJob is null ? null : FindItem(selectedJob);
        }
        finally
        {
            _moving = false;
        }
        if (hadFocus) items[index].Focus(focusMethod);
        _jobsReordered.OnNext(Jobs.ToList());
    }

    /// <summary>Place of each item relative to the list; null when hidden (search) or not shown (scrolled away).</summary>
    private List<JobItemSpan?> ItemSpans() =>
        JobItems.Select(i => i.IsVisible && i.TranslatePoint(default, lstJobs) is { } top
            ? new JobItemSpan(top.Y, i.Bounds.Height)
            : (JobItemSpan?)null).ToList();

    private ListBoxItem? ItemOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is BackupJob);

    /// <summary>Opacity of the dragged job left in its place, under its see-through copy.</summary>
    private const double DraggedItemOpacity = 0.35;

    /// <summary>How far right of its job the see-through copy is drawn, so the start of the drop line stays in sight.</summary>
    private const double GhostIndent = 16;

    /// <summary>The drag starts: the job dims in its place, a see-through copy of it shows under the pointer.</summary>
    private void StartDrag(ListBoxItem item)
    {
        item.Opacity = DraggedItemOpacity;
        var left = (item.TranslatePoint(default, lstJobs)?.X ?? 0) + GhostIndent;
        bdrDragGhost.Child = JobItemContent((BackupJob)item.Tag!);
        bdrDragGhost.Width = Math.Max(0, item.Bounds.Width - GhostIndent);
        bdrDragGhost.Height = item.Bounds.Height;
        bdrDragGhost.Margin = new Thickness(left, 0, 0, 0);
        bdrDragGhost.IsVisible = true;
    }

    /// <summary>Moves the see-through copy under the pointer at <paramref name="y"/>, held where the job was grabbed.</summary>
    private void MoveGhost(double y, double grabOffset)
    {
        var top = JobListOrder.GhostTop(y, grabOffset, bdrDragGhost.Height, lstJobs.Bounds.Height);
        bdrDragGhost.Margin = new Thickness(bdrDragGhost.Margin.Left, top, 0, 0);
    }

    private void EndDrag()
    {
        if (_drag is { Item: var item }) item.Opacity = 1;
        _drag = null;
        pnlDropLine.IsVisible = false;
        bdrDragGhost.IsVisible = false;
        bdrDragGhost.Child = null;
    }

    // ------------------------------------------------------------------ Events

    private void lstJobs_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_moving) _jobSelected.OnNext(SelectedJob);
    }

    /// <summary>Alt+↑ / Alt+↓: moves the selected job.</summary>
    private void lstJobs_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Alt || lstJobs.SelectedItem is not ListBoxItem item) return;
        var target = e.Key switch
        {
            Key.Up => MoveUpTarget(item),
            Key.Down => MoveDownTarget(item),
            _ => (int?)null,
        };
        if (e.Key is not (Key.Up or Key.Down)) return;
        e.Handled = true;
        MoveJob(item, target, NavigationMethod.Directional);
    }

    /// <summary>Left button on a job: it may become a drag (the press still selects it).</summary>
    private void lstJobs_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        EndDrag();
        if (!e.GetCurrentPoint(lstJobs).Properties.IsLeftButtonPressed || ItemOf(e.Source) is not { } item) return;
        var start = e.GetPosition(lstJobs);
        var top = item.TranslatePoint(default, lstJobs)?.Y ?? start.Y;
        _drag = (item, start, start.Y - top, false);
    }

    /// <summary>
    /// Past a few pixels, the pressed job is dragged: its see-through copy follows the pointer, the line shows where it
    /// would go.
    /// </summary>
    private void lstJobs_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is not { } drag) return;
        var position = e.GetPosition(lstJobs);
        if (!drag.Dragging)
        {
            if (Math.Abs(position.Y - drag.Start.Y) < JobListOrder.DragThreshold) return;
            _drag = drag with { Dragging = true };
            e.Pointer.Capture(lstJobs);
            StartDrag(drag.Item);
        }
        MoveGhost(position.Y, drag.GrabOffset);
        var spans = ItemSpans();
        var slot = JobListOrder.DropSlot(spans, position.Y);
        var lineY = JobListOrder.DropTarget(IndexOf(drag.Item), slot) is null ? null : JobListOrder.DropLineY(spans, slot);
        pnlDropLine.IsVisible = lineY is not null;
        // Centered on the gap between two jobs
        if (lineY is { } y) pnlDropLine.Margin = new Thickness(2, Math.Max(0, y - pnlDropLine.Height / 2), 2, 0);
        e.Handled = true;
    }

    /// <summary>Releasing a dragged job puts it where the line was.</summary>
    private void lstJobs_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_drag is not { Dragging: true } drag)
        {
            EndDrag();
            return;
        }
        var slot = JobListOrder.DropSlot(ItemSpans(), e.GetPosition(lstJobs).Y);
        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
        MoveJob(drag.Item, JobListOrder.DropTarget(IndexOf(drag.Item), slot), NavigationMethod.Pointer);
    }

    private void lstJobs_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_drag is { Dragging: true }) EndDrag();
    }

    private void txtSearch_TextChanged(object? sender, TextChangedEventArgs e)
    {
        var filter = txtSearch.Text?.Trim() ?? "";
        foreach (var item in lstJobs.Items.OfType<ListBoxItem>())
            item.IsVisible = filter.Length == 0 || ((BackupJob)item.Tag!).Definition.Name.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    private void btnNewJob_Click(object? sender, RoutedEventArgs e) => _newJobRequested.OnNext(Unit.Default);

    private void btnRunAll_Click(object? sender, RoutedEventArgs e) => _runAllRequested.OnNext(Unit.Default);

    private void btnSettings_Click(object? sender, RoutedEventArgs e) => _settingsRequested.OnNext(Unit.Default);

    private void btnUpdate_Click(object? sender, RoutedEventArgs e) => _updateRequested.OnNext(Unit.Default);
}
