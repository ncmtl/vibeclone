using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: row cells (columns, dates, tooltips, dashes for missing sides) and backgrounds (density, stripes, highlight, action color).</summary>
public class CompareViewRowsTests : CompareViewTestBase
{
    [AvaloniaFact]
    public void HeaderPathsAndRows_SameColumns()
    {
        static string Columns(Grid grid) => string.Join(",", grid.ColumnDefinitions.Select(c => c.Width.ToString()));
        var rowGrid = RowGrid("notes.md");
        var headerGrid = (Grid)_view.FindControl<Border>("pnlCompareHeader")!.Child!;
        var pathsGrid = _view.FindControl<Grid>("pnlComparePaths")!;

        Assert.Equal(Columns(rowGrid), Columns(headerGrid));
        Assert.Equal(Columns(rowGrid), Columns(pathsGrid));
    }

    private static Color? BackgroundColor(Border row) => (row.Background as ISolidColorBrush)?.Color;

    /// <summary>Dashes shown in a row: tooltip of their cell, grid column.</summary>
    private List<(string? Tip, int Column)> Dashes(string rowName) =>
        RowGrid(rowName).GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Text == "—")
            .Select(t => (ToolTip.GetTip((Control)t.Parent!) as string, Grid.GetColumn((Control)t.Parent!))).ToList();

    [AvaloniaFact]
    public void MissingSide_DiscreetDashWhereTheNameWouldBe()
    {
        // maquette.png: only in the source; ancien-projet.zip: only in the destination
        Assert.Equal([("Absent de la destination", 5)], Dashes("maquette.png"));
        Assert.Equal([("Absent de la source", 0)], Dashes("ancien-projet.zip"));
        var dash = RowGrid("maquette.png").GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "—");
        Assert.True(dash.Opacity < 0.5);
    }

    [AvaloniaFact]
    public void MissingSide_PointerOnTheDashOrBesideIt_FindsTheTooltip()
    {
        var dash = RowGrid("maquette.png").GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "—");
        var cell = (Control)dash.Parent!;

        // On the dash itself (a few pixels in), then in the middle of the empty cell
        foreach (var x in new[] { dash.Bounds.Left + 8, cell.Bounds.Width / 2 })
        {
            var point = cell.TranslatePoint(new Point(x, cell.Bounds.Height / 2), _window)!.Value;
            var hit = _window.InputHitTest(point) as Control;
            var withTip = hit?.GetSelfAndLogicalAncestors().OfType<Control>().FirstOrDefault(c => ToolTip.GetTip(c) is not null);
            Assert.Equal("Absent de la destination", withTip is null ? null : ToolTip.GetTip(withTip));
        }
    }

    [AvaloniaFact]
    public void PresentOnBothSides_NoDash()
    {
        Assert.Empty(Dashes("notes.md"));
    }

    [AvaloniaFact]
    public void FolderMissingOnOneSide_DashLikeAFile_FoldArrowKept()
    {
        // Ancien/ only holds files of the destination
        var row = Row("Ancien/");

        Assert.Equal([("Absent de la source", 0)], Dashes("Ancien/"));
        var toggle = row.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "▾" or "▸");
        Assert.Equal(0, Grid.GetColumn((Control)toggle.Parent!));
        // Destination side: its name, with its path
        var name = row.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "Ancien/");
        Assert.Equal(5, Grid.GetColumn((Control)name.Parent!));
        Assert.Equal(@"D:\Docs\Ancien", Visible(ToolTip.GetTip((Control)name.Parent!) as string));
    }

    [AvaloniaFact]
    public void FolderMissingFromSource_FoldArrowStillWorks()
    {
        var toggle = Row("Ancien/").GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "▾");

        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("brouillon-v1.docx", RowNames());
    }

    [AvaloniaFact]
    public void Rows_Dense_24PixelsWhateverTheirContent()
    {
        // Folder with its toggle button, file with action buttons, conflict with its ⚠
        foreach (var name in new[] { "Projets/", "notes.md", "todo.txt" })
            Assert.Equal(24, Row(name).Bounds.Height);
    }

    [AvaloniaFact]
    public void Rows_OneVisibleRowInTwoStriped()
    {
        MoveMouseAway();

        AssertVisibleRowsAlternate();
        Assert.Null(BackgroundColor(VisibleRows[0]));
        Assert.NotNull(BackgroundColor(VisibleRows[1]));
    }

    [AvaloniaFact]
    public void Rows_StripesFollowVisibleRows()
    {
        _view.FindControl<CheckBox>("chkHideEqual")!.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        AssertVisibleRowsAlternate();

        _view.FindControl<Button>("btnCollapseAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        AssertVisibleRowsAlternate();
    }

    [AvaloniaFact]
    public void Rows_HighlightedUnderThePointer()
    {
        var row = Row("notes.md");
        MoveMouseAway();
        var atRest = BackgroundColor(row);

        MoveMouseTo(row);

        Assert.NotNull(BackgroundColor(row));
        Assert.NotEqual(atRest, BackgroundColor(row));
    }

    [AvaloniaFact]
    public void Rows_ActionColorKeptOnTopOfTheStripe()
    {
        // notes.md is copied to the destination: green tint on the border inside the row
        var tint = (ISolidColorBrush)((Border)Row("notes.md").Child!).Background!;

        Assert.Equal((0x2E, 0x9E, 0x5B), (tint.Color.R, tint.Color.G, tint.Color.B));
        Assert.True(tint.Color.A < 0x40, "The action's color must stay translucent so the stripe shows through.");
    }

    /// <summary>The text block of a row that shows the given text.</summary>
    private TextBlock Cell(string rowName, Func<string, bool> text) =>
        Row(rowName).GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text is { } s && text(s));

    [AvaloniaFact]
    public void Dates_RecentRelativeOlderShort_FullDateInTooltip()
    {
        // Sample tree: notes.md modified a few hours ago in the source, 12 days earlier in the destination.
        var recent = Cell("notes.md", s => s.StartsWith("il y a"));
        var older = Cell("notes.md", s => s.Length == "dd/MM/yy HH:mm".Length && s[2] == '/');

        Assert.Matches(@"^\d\d/\d\d/\d{4} \d\d:\d\d:\d\d$", (string)ToolTip.GetTip(recent)!);
        Assert.Matches(@"^\d\d/\d\d/\d{4} \d\d:\d\d:\d\d$", (string)ToolTip.GetTip(older)!);
    }

    [AvaloniaFact]
    public void NameTooltip_FullPathOnEachSide()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = "nas:backup", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        var tips = Row("notes.md").GetLogicalDescendants().OfType<DockPanel>()
            .Select(ToolTip.GetTip).OfType<string>().Select(Visible).ToList();

        Assert.Equal([@"C:\Docs\Projets\VibeClone\notes.md", "nas:backup/Projets/VibeClone/notes.md"], tips);
    }

    [AvaloniaFact]
    public void NameTooltip_WiderThanThemeDefault()
    {
        var name = Row("notes.md").GetLogicalDescendants().OfType<DockPanel>().First(d => ToolTip.GetTip(d) is not null);
        ToolTip.SetIsOpen(name, true);
        Dispatcher.UIThread.RunJobs();

        // The ToolTip created for a string tip is only reachable through an internal property
        var property = (AvaloniaProperty)typeof(ToolTip).GetField("ToolTipProperty", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var tip = name.GetValue(property) as ToolTip;
        Assert.NotNull(tip);
        Assert.Equal(720, tip.MaxWidth);
        ToolTip.SetIsOpen(name, false);
    }
}
