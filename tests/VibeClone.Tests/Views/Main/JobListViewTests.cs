using System.Reactive;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main;

// Headless UI tests of the sidebar: job items, selection, search, summary, buttons and rclone status.
public class JobListViewTests
{
    private readonly JobListView _view = new();
    private readonly Window _window;
    private readonly List<BackupJob?> _selected = new();

    public JobListViewTests()
    {
        _window = new Window { Content = _view, Width = 320, Height = 700 };
        _window.Show();
        _view.JobSelected.Subscribe(_selected.Add);
    }

    private static BackupJob NewJob(string name, SyncMode mode = SyncMode.Copy) => new(new JobDefinition { Name = name, Mode = mode });

    private T Control<T>(string name) where T : Control => _view.FindControl<T>(name)!;

    private List<ListBoxItem> Items => Control<ListBox>("lstJobs").Items.OfType<ListBoxItem>().ToList();

    private List<string> VisibleNames => Items.Where(i => i.IsVisible).Select(i => ((BackupJob)i.Tag!).Definition.Name).ToList();

    private ListBoxItem Item(BackupJob job) => Items.Single(i => i.Tag == job);

    private static List<string?> Texts(ListBoxItem item) => item.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

    private string Summary => Control<TextBlock>("lblSummary").Text!;

    private void TypeSearch(string text)
    {
        var box = Control<TextBox>("txtSearch");
        box.Focus();
        box.Text = "";
        _window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    // ------------------------------------------------------------------ Items

    [AvaloniaFact]
    public void AddJob_ItemShowsNameModeAndStatus()
    {
        var job = NewJob("Photos", SyncMode.Sync);

        _view.AddJob(job);

        Assert.Equal(["Photos", "Miroir · Jamais exécuté"], Texts(Item(job)));
        Assert.Null(_view.SelectedJob);
    }

    [AvaloniaFact]
    public void AddJob_Select_SelectsAndReports()
    {
        var job = NewJob("Photos");

        _view.AddJob(job, select: true);

        Assert.Same(job, _view.SelectedJob);
        Assert.Equal([job], _selected);
    }

    [AvaloniaFact]
    public void Item_DotInStatusColor()
    {
        var job = NewJob("Photos");
        job.RunState.Status = JobStatus.Error;

        _view.AddJob(job);

        var dot = Item(job).GetLogicalDescendants().OfType<Ellipse>().Single();
        Assert.Equal(JobDisplay.StatusColor(JobStatus.Error), ((ISolidColorBrush)dot.Fill!).Color);
    }

    [AvaloniaFact]
    public void RefreshJob_Running_ProgressShown_ThenGoneWhenDone()
    {
        var job = NewJob("Photos");
        _view.AddJob(job);

        job.RunState.Status = JobStatus.Running;
        job.RunState.Progress = 40;
        _view.RefreshJob(job);
        var bar = Item(job).GetLogicalDescendants().OfType<ProgressBar>().Single();
        Assert.Equal(40, bar.Value);
        Assert.Contains("Copie · En cours 40 %", Texts(Item(job)));

        job.RunState.Status = JobStatus.Success;
        _view.RefreshJob(job);
        Assert.Empty(Item(job).GetLogicalDescendants().OfType<ProgressBar>());
    }

    [AvaloniaFact]
    public void RefreshJob_Renamed_NameUpdated()
    {
        var job = NewJob("Photos");
        _view.AddJob(job);

        job.Definition.Name = "Mes photos";
        _view.RefreshJob(job);

        Assert.Equal("Mes photos", Texts(Item(job))[0]);
    }

    [AvaloniaFact]
    public void RefreshJob_UnknownJob_Ignored()
    {
        _view.AddJob(NewJob("Photos"));

        _view.RefreshJob(NewJob("Autre"));

        Assert.Single(Items);
    }

    // ------------------------------------------------------------------ Selection

    [AvaloniaFact]
    public void RemoveJob_SelectedOne_FirstSelectedInstead()
    {
        var first = NewJob("A");
        var second = NewJob("B");
        _view.AddJob(first);
        _view.AddJob(second, select: true);

        _view.RemoveJob(second);

        Assert.Same(first, _view.SelectedJob);
        Assert.Single(Items);
    }

    [AvaloniaFact]
    public void RemoveJob_LastOne_NothingSelected()
    {
        var job = NewJob("A");
        _view.AddJob(job, select: true);

        _view.RemoveJob(job);

        Assert.Null(_view.SelectedJob);
        Assert.Null(_selected[^1]);
        Assert.Empty(Items);
    }

    [AvaloniaFact]
    public void SelectFirst_AndClearSelection()
    {
        var first = NewJob("A");
        _view.AddJob(first);
        _view.AddJob(NewJob("B"));

        _view.SelectFirst();
        Assert.Same(first, _view.SelectedJob);

        _view.ClearSelection();
        Assert.Null(_view.SelectedJob);
        Assert.Equal([first, null], _selected);
    }

    [AvaloniaFact]
    public void SelectFirst_EmptyList_Nothing()
    {
        _view.SelectFirst();

        Assert.Null(_view.SelectedJob);
        Assert.Empty(_selected);
    }

    // ------------------------------------------------------------------ Search

    [AvaloniaFact]
    public void Search_HidesOtherJobs_CaseIgnored()
    {
        _view.AddJob(NewJob("Photos"));
        _view.AddJob(NewJob("Documents"));
        _view.AddJob(NewJob("Photos de vacances"));

        TypeSearch("PHOTO");

        Assert.Equal(["Photos", "Photos de vacances"], VisibleNames);
    }

    [AvaloniaFact]
    public void Search_SpacesAroundIgnored_ClearedShowsAll()
    {
        _view.AddJob(NewJob("Photos"));
        _view.AddJob(NewJob("Documents"));

        TypeSearch("  docu ");
        Assert.Equal(["Documents"], VisibleNames);

        TypeSearch("");
        Assert.Equal(["Photos", "Documents"], VisibleNames);
    }

    // ------------------------------------------------------------------ Reorder

    private (BackupJob A, BackupJob B, BackupJob C) AddThree()
    {
        var (a, b, c) = (NewJob("A"), NewJob("B"), NewJob("C"));
        _view.AddJob(a);
        _view.AddJob(b);
        _view.AddJob(c);
        Dispatcher.UIThread.RunJobs();
        return (a, b, c);
    }

    private List<string> Names => Items.Select(i => ((BackupJob)i.Tag!).Definition.Name).ToList();

    private List<List<string>> ReportedOrders()
    {
        var orders = new List<List<string>>();
        _view.JobsReordered.Subscribe(jobs => orders.Add(jobs.Select(j => j.Definition.Name).ToList()));
        return orders;
    }

    private void SelectAndFocus(BackupJob job)
    {
        Control<ListBox>("lstJobs").SelectedItem = Item(job);
        Item(job).Focus();
        Dispatcher.UIThread.RunJobs();
    }

    private void PressAlt(PhysicalKey key)
    {
        _window.KeyPressQwerty(key, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();
    }

    private MenuItem MoveMenuItem(BackupJob job, string header)
    {
        var menu = (MenuFlyout)Item(job).ContextFlyout!;
        menu.ShowAt(Item(job));
        Dispatcher.UIThread.RunJobs();
        return menu.Items.OfType<MenuItem>().Single(m => MenuTexts(m)[0] == header);
    }

    /// <summary>Texts of a menu item: its header, then its shortcut if it shows one.</summary>
    private static List<string?> MenuTexts(MenuItem item) =>
        item.Header is string text ? [text] : ((Panel)item.Header!).Children.OfType<TextBlock>().Select(t => t.Text).ToList();

    private Point Center(BackupJob job) => Item(job).TranslatePoint(new Point(40, Item(job).Bounds.Height / 2), _window)!.Value;

    private void Drag(Point from, params Point[] path)
    {
        _window.MouseDown(from, MouseButton.Left);
        foreach (var point in path) _window.MouseMove(point, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
    }

    private void Drop(Point at)
    {
        _window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void AltDown_MovesTheSelectedJob_KeepsItSelectedAndFocused()
    {
        var (a, _, _) = AddThree();
        var orders = ReportedOrders();
        SelectAndFocus(a);
        _selected.Clear();

        PressAlt(PhysicalKey.ArrowDown);

        Assert.Equal(["B", "A", "C"], Names);
        Assert.Equal([["B", "A", "C"]], orders);
        Assert.Same(a, _view.SelectedJob);
        Assert.Empty(_selected);
        Assert.True(Item(a).IsKeyboardFocusWithin);

        PressAlt(PhysicalKey.ArrowDown);
        Assert.Equal(["B", "C", "A"], Names);
    }

    [AvaloniaFact]
    public void AltUp_MovesTheSelectedJob_NothingWhenFirst()
    {
        var (_, _, c) = AddThree();
        var orders = ReportedOrders();
        SelectAndFocus(c);

        PressAlt(PhysicalKey.ArrowUp);
        PressAlt(PhysicalKey.ArrowUp);
        PressAlt(PhysicalKey.ArrowUp);

        Assert.Equal(["C", "A", "B"], Names);
        Assert.Equal(2, orders.Count);
        Assert.Same(c, _view.SelectedJob);
    }

    [AvaloniaFact]
    public void ArrowWithoutAlt_StillChangesTheSelection()
    {
        var (a, b, _) = AddThree();
        var orders = ReportedOrders();
        SelectAndFocus(a);

        _window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["A", "B", "C"], Names);
        Assert.Same(b, _view.SelectedJob);
        Assert.Empty(orders);
    }

    [AvaloniaFact]
    public void AltDown_WithSearch_SkipsHiddenJobs()
    {
        var (a, _, _) = AddThree();
        TypeSearch("a");
        _view.AddJob(NewJob("Ab"));     // shown only once searched again
        TypeSearch("a");
        SelectAndFocus(a);

        PressAlt(PhysicalKey.ArrowDown);

        Assert.Equal(["B", "C", "Ab", "A"], Names);
    }

    [AvaloniaFact]
    public void Menu_MovesTheJob_SelectionUnchanged()
    {
        var (a, b, c) = AddThree();
        var orders = ReportedOrders();
        _view.AddJob(NewJob("D"), select: true);
        var selected = _view.SelectedJob;

        MoveMenuItem(c, "Placer en premier").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(["C", "A", "B", "D"], Names);

        MoveMenuItem(c, "Placer en dernier").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(["A", "B", "D", "C"], Names);

        MoveMenuItem(b, "Monter").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(["B", "A", "D", "C"], Names);

        MoveMenuItem(a, "Descendre").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(["B", "D", "A", "C"], Names);

        Assert.Equal(4, orders.Count);
        Assert.Same(selected, _view.SelectedJob);
    }

    [AvaloniaFact]
    public void Menu_DisabledWhereTheJobCannotGo()
    {
        var (a, b, c) = AddThree();

        Assert.False(MoveMenuItem(a, "Monter").IsEnabled);
        Assert.False(MoveMenuItem(a, "Placer en premier").IsEnabled);
        Assert.True(MoveMenuItem(a, "Descendre").IsEnabled);
        Assert.True(MoveMenuItem(b, "Monter").IsEnabled);
        Assert.False(MoveMenuItem(c, "Descendre").IsEnabled);
        Assert.False(MoveMenuItem(c, "Placer en dernier").IsEnabled);
    }

    [AvaloniaFact]
    public void Menu_ShowsTheShortcuts()
    {
        var (a, _, _) = AddThree();

        Assert.Equal(["Monter", "Alt+↑"], MenuTexts(MoveMenuItem(a, "Monter")));
        Assert.Equal(["Descendre", "Alt+↓"], MenuTexts(MoveMenuItem(a, "Descendre")));
        Assert.Equal(["Placer en premier"], MenuTexts(MoveMenuItem(a, "Placer en premier")));
    }

    [AvaloniaFact]
    public void Drag_DownBetweenTwoJobs_MovedThere()
    {
        var (a, b, c) = AddThree();
        var orders = ReportedOrders();
        var start = Center(a);
        // Below B's middle, above C's: between B and C
        var target = new Point(start.X, (Center(b).Y + Center(c).Y) / 2);

        Drag(start, start + new Point(0, 10), target);
        var line = Control<Grid>("pnlDropLine");
        Assert.True(line.IsVisible);
        Assert.Equal(Item(c).TranslatePoint(default, Control<ListBox>("lstJobs"))!.Value.Y - line.Height / 2, line.Margin.Top, 1);

        Drop(target);

        Assert.Equal(["B", "A", "C"], Names);
        Assert.Equal([["B", "A", "C"]], orders);
        Assert.False(line.IsVisible);
    }

    [AvaloniaFact]
    public void Drag_SeeThroughCopyFollowsThePointer_JobDimmedInItsPlace()
    {
        var (a, b, _) = AddThree();
        var list = Control<ListBox>("lstJobs");
        var ghost = Control<Border>("bdrDragGhost");
        var start = Center(a);
        var grabOffset = start.Y - Item(a).TranslatePoint(default, _window)!.Value.Y;
        Assert.False(ghost.IsVisible);

        Drag(start, start + new Point(0, 10), Center(b));

        Assert.True(ghost.IsVisible);
        Assert.Equal(["A", "Copie · Jamais exécuté"], ghost.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal(Item(a).Bounds.Width - 16, ghost.Width);
        Assert.Equal(Item(a).TranslatePoint(default, list)!.Value.X + 16, ghost.Margin.Left, 1);
        Assert.Equal(Item(a).Bounds.Height, ghost.Height);
        Assert.InRange(ghost.Opacity, 0.1, 0.9);
        Assert.False(ghost.IsHitTestVisible);
        var pointerInList = _window.TranslatePoint(Center(b), list)!.Value.Y;
        Assert.Equal(pointerInList - grabOffset, ghost.Margin.Top, 1);
        Assert.True(Item(a).Opacity < 1);

        Drop(Center(b));

        Assert.False(ghost.IsVisible);
        Assert.Null(ghost.Child);
        Assert.All(Items, i => Assert.Equal(1, i.Opacity));
    }

    [AvaloniaFact]
    public void DropLine_DrawnOverTheCopy()
    {
        var line = Control<Grid>("pnlDropLine");
        var ghost = Control<Border>("bdrDragGhost");
        var layers = ((Panel)line.Parent!).Children;

        Assert.Same(layers, ((Panel)ghost.Parent!).Children);
        Assert.True(layers.IndexOf(line) > layers.IndexOf(ghost));
    }

    [AvaloniaFact]
    public void Press_WithoutMoving_NoCopy()
    {
        var (a, _, _) = AddThree();

        Drag(Center(a), Center(a) + new Point(0, 2));

        Assert.False(Control<Border>("bdrDragGhost").IsVisible);
        Assert.Equal(1, Item(a).Opacity);
        Drop(Center(a));
    }

    [AvaloniaFact]
    public void Drag_UpToTheTop_MovedFirst_AndSelected()
    {
        var (_, _, c) = AddThree();
        var start = Center(c);
        var top = new Point(start.X, Item(JobAt(0)).TranslatePoint(new Point(0, 2), _window)!.Value.Y);

        Drag(start, start - new Point(0, 10), top);
        Drop(top);

        Assert.Equal(["C", "A", "B"], Names);
        Assert.Same(c, _view.SelectedJob);
    }

    [AvaloniaFact]
    public void Drag_BelowTheList_MovedLast()
    {
        var (a, _, c) = AddThree();
        var start = Center(a);
        var below = new Point(start.X, Center(c).Y + Item(c).Bounds.Height);

        Drag(start, start + new Point(0, 10), below);
        Drop(below);

        Assert.Equal(["B", "C", "A"], Names);
    }

    [AvaloniaFact]
    public void Drag_OntoItself_NoLineNoMove()
    {
        var (a, _, _) = AddThree();
        var orders = ReportedOrders();
        var start = Center(a);
        var nearby = start + new Point(0, 8);

        Drag(start, nearby);
        Assert.False(Control<Grid>("pnlDropLine").IsVisible);
        Drop(nearby);

        Assert.Equal(["A", "B", "C"], Names);
        Assert.Empty(orders);
    }

    [AvaloniaFact]
    public void Click_WithoutMoving_SelectsOnly()
    {
        var (_, b, _) = AddThree();
        var orders = ReportedOrders();

        Drag(Center(b));
        Drop(Center(b));

        Assert.Equal(["A", "B", "C"], Names);
        Assert.Same(b, _view.SelectedJob);
        Assert.Empty(orders);
    }

    private BackupJob JobAt(int index) => (BackupJob)Items[index].Tag!;

    // ------------------------------------------------------------------ Summary

    [AvaloniaFact]
    public void Summary_FollowsJobsAndRuns()
    {
        Assert.Equal("0 job", Summary);
        var job = NewJob("A");
        _view.AddJob(job);
        _view.AddJob(NewJob("B"));
        Assert.Equal("2 jobs", Summary);

        job.RunState.Status = JobStatus.Running;
        _view.RefreshJob(job);
        Assert.Equal("2 jobs · 1 en cours", Summary);

        _view.RemoveJob(job);
        Assert.Equal("1 job", Summary);
    }

    // ------------------------------------------------------------------ Buttons

    [AvaloniaFact]
    public void Buttons_ReportTheirRequest()
    {
        var requests = new List<string>();
        _view.NewJobRequested.Subscribe((Unit _) => requests.Add("new"));
        _view.RunAllRequested.Subscribe((Unit _) => requests.Add("runAll"));
        _view.SettingsRequested.Subscribe((Unit _) => requests.Add("settings"));

        foreach (var name in new[] { "btnNewJob", "btnRunAll", "btnSettings" })
            Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(["new", "runAll", "settings"], requests);
    }

    [AvaloniaFact]
    public void SetSettingsActive_HighlightsTheButton()
    {
        _view.SetSettingsActive(true);
        Assert.Contains("accent", Control<Button>("btnSettings").Classes);

        _view.SetSettingsActive(false);
        Assert.DoesNotContain("accent", Control<Button>("btnSettings").Classes);
    }

    // ------------------------------------------------------------------ Update button

    [AvaloniaFact]
    public void UpdateButton_HiddenUntilAVersionIsFound()
    {
        Assert.False(Control<Button>("btnUpdate").IsVisible);
    }

    [AvaloniaFact]
    public void SetUpdateButton_ShowsTextWithTip_NullHides()
    {
        var button = Control<Button>("btnUpdate");

        _view.SetUpdateButton(new UpdateButtonDisplay("⬆  Mise à jour 1.3.0 disponible", "Installer…"));
        Assert.True(button.IsVisible);
        Assert.Equal("⬆  Mise à jour 1.3.0 disponible", button.Content);
        Assert.Equal("Installer…", ToolTip.GetTip(button));

        _view.SetUpdateButton(null);
        Assert.False(button.IsVisible);
    }

    [AvaloniaFact]
    public void UpdateButton_Clicked_Reported()
    {
        var requests = 0;
        _view.UpdateRequested.Subscribe((Unit _) => requests++);
        _view.SetUpdateButton(new UpdateButtonDisplay("⬆", "tip"));

        Control<Button>("btnUpdate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(1, requests);
    }

    // ------------------------------------------------------------------ Title

    [AvaloniaFact]
    public void Title_LogoLoadedFromAssets()
    {
        var logo = Control<Image>("imgLogo");

        Assert.NotNull(logo.Source);
        Assert.Equal(28, logo.Width);
    }

    // ------------------------------------------------------------------ Version

    [AvaloniaFact]
    public void Version_ShortAtBottomLeft_OnTheRcloneLine_FullTextInTooltip()
    {
        var label = Control<TextBlock>("lblVersion");

        _view.SetVersion("1.2.0");

        Assert.Equal("v1.2.0", label.Text);
        Assert.Equal("Version installée : 1.2.0", ToolTip.GetTip(label));
        Assert.Equal(HorizontalAlignment.Left, label.HorizontalAlignment);
        var rclone = Control<TextBlock>("lblRclone");
        Assert.Same(label.Parent, rclone.Parent);
        Assert.Equal(0, Grid.GetColumn(label));
        Assert.Equal(1, Grid.GetColumn(rclone));
        Assert.Equal(HorizontalAlignment.Right, rclone.HorizontalAlignment);
        Assert.True(label.IsVisible);
    }

    // ------------------------------------------------------------------ rclone status

    [AvaloniaFact]
    public void RcloneStatus_Ready_DiscreetWithPathInTooltip()
    {
        var label = Control<TextBlock>("lblRclone");

        _view.SetRcloneStatus(new RcloneInfo(RcloneState.Ready, @"C:\rclone\rclone.exe", Version: new Version(1, 68, 2)));

        Assert.Equal("rclone v1.68.2 · prêt", label.Text);
        Assert.Equal(@"C:\rclone\rclone.exe", ToolTip.GetTip(label));
        Assert.Equal(0.65, label.Opacity);
    }

    [AvaloniaFact]
    public void RcloneStatus_Problem_InRed_ThenBackToNormal()
    {
        var label = Control<TextBlock>("lblRclone");

        _view.SetRcloneStatus(new RcloneInfo(RcloneState.NotFound));
        Assert.Equal("rclone introuvable", label.Text);
        Assert.Same(Brushes.IndianRed, label.Foreground);
        Assert.Equal(1, label.Opacity);

        _view.SetRcloneStatus(null);
        Assert.Equal("rclone · vérification…", label.Text);
        Assert.NotSame(Brushes.IndianRed, label.Foreground);
        Assert.Equal(0.65, label.Opacity);
    }
}
