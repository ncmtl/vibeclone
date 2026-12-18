using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>
/// Preview grid during a run: a file transferred slowly (in flight for <see cref="CompareTransfers.SlowAfter"/> or
/// more) gets a thin progress bar on its row, under the side it is written to.
/// </summary>
public class CompareViewTransfersTests : CompareViewTestBase
{
    private static readonly DateTime T0 = new(2026, 12, 11, 10, 0, 0);
    private static readonly DateTime Slow = T0 + CompareTransfers.SlowAfter;

    // Bisync sample: maquette.png is new in the source (copied to the destination), réunions.md newer in the
    // destination (copied to the source).
    private static FileProgress Mockup(long done) => new("Projets/VibeClone/maquette.png", done, 1_240_000);
    private static readonly FileProgress Meetings = new("Notes/réunions.md", 6_200, 12_400);

    public CompareViewTransfersTests() => _view.SetReadOnly(true);

    private void Report(DateTime now, params FileProgress[] transferring)
    {
        _view.ShowTransfers(transferring, now);
        Dispatcher.UIThread.RunJobs();
    }

    private CompareTransferBar? Bar(string name) => RowGrid(name).Children.OfType<CompareTransferBar>().SingleOrDefault();

    [AvaloniaFact]
    public void QuickTransfer_NoBar()
    {
        Report(T0, Mockup(100_000));

        Assert.Null(Bar("maquette.png"));
    }

    [AvaloniaFact]
    public void SlowTransfer_BarWithItsProgress_UnderTheDestination_InTheActionColor()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        var bar = Bar("maquette.png")!;
        Assert.Equal(0.5, bar.Fraction);
        Assert.Equal(CompareRow.RightNameColumn, Grid.GetColumn(bar));
        Assert.Equal(3, Grid.GetColumnSpan(bar));
        Assert.Equal(CompareActionDisplay.CopyToRightColor, bar.Color);
        Assert.Equal("Transfert en cours : 50 % (620 Ko sur 1,2 Mo)", ToolTip.GetTip(bar));
    }

    [AvaloniaFact]
    public void CopyToTheSource_BarUnderTheSource()
    {
        Report(T0, Meetings);
        Report(Slow, Meetings);

        var bar = Bar("réunions.md")!;
        Assert.Equal(0, Grid.GetColumn(bar));
        Assert.Equal(CompareActionDisplay.CopyToLeftColor, bar.Color);
    }

    [AvaloniaFact]
    public void BarMoves_WithoutRebuildingTheRow()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(310_000));
        var grid = RowGrid("maquette.png");
        var bar = Bar("maquette.png");

        Report(Slow + TimeSpan.FromMilliseconds(200), Mockup(930_000));

        Assert.Same(grid, RowGrid("maquette.png"));
        Assert.Same(bar, Bar("maquette.png"));
        Assert.Equal(0.75, bar!.Fraction);
    }

    [AvaloniaFact]
    public void FileDone_BarGone_EqualSignInstead()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        _view.MarkDone([new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight)]);
        Report(Slow + TimeSpan.FromMilliseconds(200));

        Assert.Null(Bar("maquette.png"));
        Assert.Empty(ActionButtons(Row("maquette.png")));
    }

    [AvaloniaFact]
    public void RowRedrawn_KeepsTheBar()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        // Another file done: every row built is redrawn
        _view.MarkDone([new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToRight)]);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0.5, Bar("maquette.png")!.Fraction);
    }

    private void ToggleFolder(string name)
    {
        Row(name).GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "▾" or "▸")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void OpenFolder_NoBar_ItsFileHasIt()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        Assert.Null(Bar("VibeClone/"));
        Assert.NotNull(Bar("maquette.png"));
    }

    [AvaloniaFact]
    public void FoldedFolder_BarOfItsFile()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        ToggleFolder("VibeClone/");

        var bar = Bar("VibeClone/")!;
        Assert.Equal(0.5, bar.Fraction);
        Assert.Equal(CompareRow.RightNameColumn, Grid.GetColumn(bar));
        Assert.Equal(CompareActionDisplay.CopyToRightColor, bar.Color);
        // Up to the outer folder when it is folded too
        ToggleFolder("Projets/");
        Assert.Equal(0.5, Bar("Projets/")!.Fraction);
    }

    [AvaloniaFact]
    public void FoldedFolder_BarFollowsTheReports_ThenGoesWhenTheFileIsDone()
    {
        ToggleFolder("VibeClone/");
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(310_000));
        Assert.Equal(0.25, Bar("VibeClone/")!.Fraction);

        Report(Slow + TimeSpan.FromMilliseconds(200), Mockup(930_000));
        Assert.Equal(0.75, Bar("VibeClone/")!.Fraction);

        _view.MarkDone([new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight)]);
        Report(Slow + TimeSpan.FromMilliseconds(400));
        Assert.Null(Bar("VibeClone/"));
    }

    [AvaloniaFact]
    public void FolderOpenedAgain_BarBackOnTheFile()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));
        ToggleFolder("VibeClone/");

        ToggleFolder("VibeClone/");

        Assert.Null(Bar("VibeClone/"));
        Assert.Equal(0.5, Bar("maquette.png")!.Fraction);
    }

    [AvaloniaFact]
    public void RunOver_BarsGone()
    {
        Report(T0, Mockup(100_000));
        Report(Slow, Mockup(620_000));

        _view.SetReadOnly(false);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(Bar("maquette.png"));
        // And they do not come back with the next run's first report
        _view.SetReadOnly(true);
        Report(Slow + TimeSpan.FromSeconds(1), Mockup(620_000));
        Assert.Null(Bar("maquette.png"));
    }
}
