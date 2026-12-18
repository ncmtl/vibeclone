using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: virtualized list (only the rows around the viewport are built), on a big generated tree.</summary>
public class CompareViewVirtualizationTests : CompareViewTestBase
{
    private ScrollViewer Scroller => _view.FindControl<ScrollViewer>("scrCompare")!;

    /// <summary>Shows a folder "Gros" holding that many new files, fichier-00001.txt and on (bidirectional job).</summary>
    private void ShowBigTree(int files)
    {
        var folder = new CompareEntry { Name = "Gros", IsFolder = true };
        for (var i = 1; i <= files; i++)
            folder.Children.Add(new CompareEntry
            {
                Name = $"fichier-{i:00000}.txt", Parent = folder, State = CompareState.LeftOnly,
                LeftSize = 1000 + i, LeftDate = new DateTime(2026, 1, 1).AddMinutes(i),
            });
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, [folder]);
        Dispatcher.UIThread.RunJobs();
    }

    private void ScrollTo(double y)
    {
        Scroller.Offset = new Vector(0, y);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Virtualized_OnlyRowsAroundTheViewportBuilt()
    {
        ShowBigTree(5000);

        // The grid is as tall as all its rows, but only a screenful (plus a margin) exists
        Assert.Equal(5001 * CompareRowWindow.RowPitch, RowsPanel.Height);
        var built = RowsPanel.Children.Count;
        Assert.InRange(built, 20, (int)(Scroller.Viewport.Height / CompareRowWindow.RowPitch) + 2 * CompareRowWindow.Buffer + 2);
        Assert.Equal("Gros/", RowNames()[0]);
        Assert.Equal("fichier-00001.txt", RowNames()[1]);
    }

    [AvaloniaFact]
    public void Virtualized_Scrolling_BuildsTheRowsThere_AtTheirPlace()
    {
        ShowBigTree(5000);

        ScrollTo(2500 * CompareRowWindow.RowPitch);

        var row = Row("fichier-02500.txt");
        Assert.Equal(2500 * CompareRowWindow.RowPitch, row.Margin.Top);
        Assert.DoesNotContain("fichier-00001.txt", RowNames());
        Assert.True(RowsPanel.Children.Count < 100);
        // Striping follows the row's index in the whole list: row 2500 is even, 2501 odd
        Assert.DoesNotContain("striped", row.Classes);
        Assert.Contains("striped", Row("fichier-02501.txt").Classes);
        // The row is drawn on screen where the scroll put it
        var top = row.TranslatePoint(new Point(0, 0), Scroller)!.Value.Y;
        Assert.InRange(top, -1, Scroller.Viewport.Height);
    }

    [AvaloniaFact]
    public void Virtualized_Scrolling_ReusesTheRowsThatLeft()
    {
        ShowBigTree(5000);
        // Away from the top (no margin of rows above it there, so fewer rows)
        ScrollTo(1000 * CompareRowWindow.RowPitch);
        var before = RowsPanel.Children.ToHashSet();

        // Far away, then a little: every row is another entry's, none is built
        ScrollTo(2500 * CompareRowWindow.RowPitch);
        ScrollTo(2503 * CompareRowWindow.RowPitch);

        Assert.Subset(before, RowsPanel.Children.ToHashSet());
        Assert.Equal(2503 * CompareRowWindow.RowPitch, Row("fichier-02503.txt").Margin.Top);
        Assert.DoesNotContain("fichier-00001.txt", RowNames());
        // Each row shows its own entry, once
        Assert.Equal(RowNames().Count, RowNames().Distinct().Count());
        Assert.Equal(RowNames().Select(n => int.Parse(n[8..13])), Enumerable.Range(RowNames().Select(n => int.Parse(n[8..13])).Min(), RowNames().Count));
    }

    [AvaloniaFact]
    public void Virtualized_ReusedRow_ActionsOnItsNewFile()
    {
        ShowBigTree(5000);
        var job = new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Sync };
        var folder = new CompareEntry { Name = "Gros", IsFolder = true };
        for (var i = 1; i <= 5000; i++)
            folder.Children.Add(new CompareEntry
            {
                Name = $"fichier-{i:00000}.txt", Parent = folder, State = CompareState.LeftOnly,
                LeftSize = 1000 + i, LeftDate = new DateTime(2026, 1, 1).AddMinutes(i),
                Action = SyncAction.CopyToRight, DefaultAction = SyncAction.CopyToRight,
            });
        _view.Show(job, [folder]);
        Dispatcher.UIThread.RunJobs();
        ScrollTo(3000 * CompareRowWindow.RowPitch);

        ActionButtons(Row("fichier-03005.txt"))[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SyncAction.Skip, folder.Children[3004].Action);
        Assert.Equal(4999, folder.Children.Count(f => f.Action == SyncAction.CopyToRight));
    }

    [AvaloniaFact]
    public void Virtualized_ScrollToTheEnd_LastRowBuilt()
    {
        ShowBigTree(5000);

        ScrollTo(RowsPanel.Height);

        Assert.Equal("fichier-05000.txt", RowNames()[^1]);
    }

    [AvaloniaFact]
    public void Virtualized_ActionChangedFarDown_RowRedrawn_ScrollKept()
    {
        ShowBigTree(5000);
        ScrollTo(3000 * CompareRowWindow.RowPitch);
        var offset = Scroller.Offset.Y;

        // ○ on a file far down the list
        ActionButtons(Row("fichier-03005.txt"))[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(FontWeight.Bold, ActionButtons(Row("fichier-03005.txt"))[1].FontWeight);
        Assert.Equal("4999", _view.FindControl<TextBlock>("lblPreviewToRight")!.Text);
        Assert.Equal(offset, Scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void Virtualized_FoldTheFolder_GridShrinks()
    {
        ShowBigTree(5000);

        Row("Gros/").GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "▾").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Gros/"], RowNames());
        Assert.Equal(CompareRowWindow.RowPitch, RowsPanel.Height);
    }

    [AvaloniaFact]
    public void Virtualized_SearchWhileScrolledDown_ResultShown()
    {
        ShowBigTree(5000);
        ScrollTo(4000 * CompareRowWindow.RowPitch);

        TypeSearch("fichier-00042");

        Assert.Equal(["Gros/", "fichier-00042.txt"], RowNames());
        Assert.Equal(0, Scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void Virtualized_SortReversed_LastFileOnTop()
    {
        ShowBigTree(5000);

        ClickHeader("lblSortLeftName");

        Assert.Equal(["Gros/", "fichier-05000.txt", "fichier-04999.txt"], RowNames().Take(3));
    }

    [AvaloniaFact]
    public void Virtualized_ColumnsResized_AlsoOnRowsBuiltLater()
    {
        ShowBigTree(5000);
        _view.SetColumnLayout(new CompareColumnLayout(90, 140));

        ScrollTo(2000 * CompareRowWindow.RowPitch);

        Assert.Equal([90, 140, 116, 90, 140], FixedWidths(RowGrid("fichier-02000.txt")));
    }
}
