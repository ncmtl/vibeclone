using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: resizing the size and date columns with the header handles.</summary>
public class CompareViewColumnsTests : CompareViewTestBase
{
    private List<CompareColumnLayout> CollectResizes()
    {
        var resizes = new List<CompareColumnLayout>();
        _view.ColumnsResized.Subscribe(resizes.Add);
        return resizes;
    }

    [AvaloniaFact]
    public void Dates_ClearOfTheHandleAndAlignedWithTheirHeader()
    {
        double Left(Control c) => c.TranslatePoint(new Point(0, 0), _window)!.Value.X;
        var headers = HeaderGrid.Children.OfType<TextBlock>().Where(t => t.Text == "Modifié").ToList();
        var dates = Row("notes.md").GetLogicalDescendants().OfType<TextBlock>()
            .Where(t => ToolTip.GetTip(t) is string tip && tip.Contains('/')).ToList();

        for (var side = 0; side < 2; side++)
        {
            var handleCenter = CenterInWindow(Handles[side * 2 + 1]).X;
            Assert.True(Left(headers[side]) - handleCenter >= 5, $"\"Modifié\" starts {Left(headers[side]) - handleCenter} px after the handle.");
            Assert.Equal(Left(headers[side]), Left(dates[side]), precision: 0);
        }
    }

    [AvaloniaFact]
    public void Handles_OnSizeAndDateColumnsOfBothSides()
    {
        Assert.Equal([1, 2, 6, 7], Handles.Select(Grid.GetColumn));
    }

    [AvaloniaFact]
    public void DragSizeHandleLeft_WidensSizeOnBothSidesOfEveryGrid()
    {
        var resizes = CollectResizes();

        Drag(Handles[0], -30);

        double[] expected = [100, 120, 116, 100, 120];
        Assert.Equal(expected, FixedWidths(RowGrid("notes.md")));
        Assert.Equal(expected, FixedWidths(HeaderGrid));
        Assert.Equal(expected, FixedWidths(_view.FindControl<Grid>("pnlComparePaths")!));
        // Reported once, when the drag ends
        Assert.Equal(new CompareColumnLayout(100, 120), Assert.Single(resizes));
    }

    [AvaloniaFact]
    public void DragDestinationDateHandleRight_NarrowsDateOnBothSides()
    {
        var resizes = CollectResizes();

        Drag(Handles[3], 20);

        Assert.Equal([70, 100, 116, 70, 100], FixedWidths(RowGrid("notes.md")));
        Assert.Equal(new CompareColumnLayout(70, 100), Assert.Single(resizes));
    }

    [AvaloniaFact]
    public void Drag_HandleFollowsThePointer()
    {
        var before = CenterInWindow(Handles[1]).X;

        Drag(Handles[1], -40);

        Assert.Equal(before - 40, CenterInWindow(Handles[1]).X, precision: 0);
    }

    [AvaloniaFact]
    public void ClickWithoutMoving_NothingReported()
    {
        var resizes = CollectResizes();

        Drag(Handles[0], 0);

        Assert.Empty(resizes);
        Assert.Equal([70, 120, 116, 70, 120], FixedWidths(HeaderGrid));
    }

    [AvaloniaFact]
    public void DoubleClick_PutsBackDefaultWidth()
    {
        _view.SetColumnLayout(new CompareColumnLayout(150, 180));
        Dispatcher.UIThread.RunJobs();
        var resizes = CollectResizes();

        var center = CenterInWindow(Handles[2]);
        _window.MouseDown(center, MouseButton.Left);
        _window.MouseUp(center, MouseButton.Left);
        _window.MouseDown(center, MouseButton.Left);
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([70, 180, 116, 70, 180], FixedWidths(RowGrid("notes.md")));
        Assert.Equal(new CompareColumnLayout(70, 180), Assert.Single(resizes));
    }

    [AvaloniaFact]
    public void SetColumnLayout_AppliesToShownAndNextComparisons()
    {
        _view.SetColumnLayout(new CompareColumnLayout(90, 140));
        Assert.Equal([90, 140, 116, 90, 140], FixedWidths(RowGrid("notes.md")));

        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Sync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([90, 140, 116, 90, 140], FixedWidths(RowGrid("notes.md")));
    }
}
