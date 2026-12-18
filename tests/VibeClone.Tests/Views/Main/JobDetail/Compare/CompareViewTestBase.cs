using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>
/// Headless UI tests of the preview grid, on the small sample comparison (RcloneMockData.Small, bidirectional
/// job unless <see cref="Mode"/> says otherwise): the window, the view and the helpers shared by the
/// CompareView*Tests classes (one per feature).
/// </summary>
public abstract class CompareViewTestBase
{
    protected readonly CompareView _view = new();
    protected readonly Window _window;

    /// <summary>Mode of the job shown. A bidirectional preview is read-only: tests that choose actions use another mode.</summary>
    protected virtual SyncMode Mode => SyncMode.Bisync;

    protected CompareViewTestBase()
    {
        _window = new Window { Content = _view, Width = 1100, Height = 900 };
        _window.Show();
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = Mode }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();
    }

    protected Panel RowsPanel => _view.FindControl<Panel>("pnlCompare")!;

    /// <summary>
    /// Rows built, in display order (top to bottom). The list is virtualized: rows hidden by the filters, folded or
    /// far from the viewport do not exist; the sample tree is small enough for all the others to be built.
    /// </summary>
    protected List<Border> VisibleRows => RowsPanel.Children.OfType<Border>().OrderBy(r => r.Margin.Top).ToList();

    /// <summary>Row of the comparison whose source or destination side shows this name.</summary>
    protected Border Row(string name) =>
        VisibleRows.Single(r => r.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == name));

    /// <summary>Grid of a row's cells (inside the border carrying the action's color).</summary>
    protected Grid RowGrid(string name) => (Grid)((Border)Row(name).Child!).Child!;

    /// <summary>Shows the equal files too (hidden by default).</summary>
    protected void ShowEqualFiles()
    {
        _view.FindControl<CheckBox>("chkHideEqual")!.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The ← ○ → buttons of a row, in that order.</summary>
    protected static List<Button> ActionButtons(Border row) =>
        row.GetLogicalDescendants().OfType<Button>().Where(b => b.Content is "←" or "○" or "→").ToList();

    protected void MoveMouseTo(Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), _window)!.Value;
        _window.MouseMove(center);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Puts the mouse on the toolbar, away from every row.</summary>
    protected void MoveMouseAway() => MoveMouseTo(_view.FindControl<CheckBox>("chkHideEqual")!);

    // Paths carry invisible wrap hints (word joiner, zero-width space): compare what is visible
    protected static string? Visible(string? text) => text?.Replace("\u2060", "").Replace("\u200B", "");

    protected string? Shown(string labelName) => Visible(_view.FindControl<TextBlock>(labelName)!.Text);

    /// <summary>Name of every row shown, in their order: source side, or destination side when missing from the source.</summary>
    protected List<string> RowNames() =>
        VisibleRows
            .Select(r => ((Grid)((Border)r.Child!).Child!).Children.OfType<DockPanel>().Select(NameIn).First(n => n != "—")).ToList();

    /// <summary>Text of a name cell: its last text block (after the fold arrow or the spacer).</summary>
    protected static string NameIn(DockPanel cell) => cell.Children.OfType<TextBlock>().Last().Text ?? "";

    protected void ClickHeader(string labelName)
    {
        var label = _view.FindControl<TextBlock>(labelName)!;
        var center = CenterInWindow(label);
        _window.MouseDown(center, MouseButton.Left);
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    protected TextBox SearchBox => _view.FindControl<TextBox>("txtCompareSearch")!;

    protected TextBlock NoMatch => _view.FindControl<TextBlock>("lblCompareNoMatch")!;

    protected void TypeSearch(string text)
    {
        SearchBox.Focus();
        _window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    protected void AssertVisibleRowsAlternate()
    {
        var rows = VisibleRows;
        Assert.True(rows.Count > 2);
        Assert.All(rows.Where((_, i) => i % 2 == 0), r => Assert.DoesNotContain("striped", r.Classes));
        Assert.All(rows.Where((_, i) => i % 2 == 1), r => Assert.Contains("striped", r.Classes));
    }

    protected Grid HeaderGrid => _view.FindControl<Grid>("grdCompareHeader")!;

    /// <summary>Resize handles of the header: size, date (source side), size, date (destination side).</summary>
    protected List<Border> Handles => HeaderGrid.Children.OfType<Border>().Where(b => b.Cursor is not null).ToList();

    /// <summary>Widths of the fixed columns of a grid: size, date, action, size, date (the state column aside).</summary>
    protected static double[] FixedWidths(Grid grid) =>
        new[] { 1, 2, 4, 6, 7 }.Select(i => grid.ColumnDefinitions[i].Width.Value).ToArray();

    protected Point CenterInWindow(Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), _window)!.Value;

    /// <summary>Real mouse drag of a handle by dx pixels.</summary>
    protected void Drag(Border handle, double dx)
    {
        var start = CenterInWindow(handle);
        _window.MouseDown(start, MouseButton.Left);
        _window.MouseMove(start + new Point(dx / 2, 0), RawInputModifiers.LeftMouseButton);
        _window.MouseMove(start + new Point(dx, 0), RawInputModifiers.LeftMouseButton);
        _window.MouseUp(start + new Point(dx, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
