using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>
/// Preview grid during a run: it stays where the user scrolled it (rclone processes the files in an order of its
/// own, following them made the grid jump around).
/// </summary>
public class CompareViewRunScrollTests : CompareViewTestBase
{
    private ScrollViewer Scroller => _view.FindControl<ScrollViewer>("scrCompare")!;

    /// <summary>Shows a folder "Gros" holding 500 new files, fichier-001.txt and on (row i for file i).</summary>
    public CompareViewRunScrollTests()
    {
        var folder = new CompareEntry { Name = "Gros", IsFolder = true };
        for (var i = 1; i <= 500; i++)
            folder.Children.Add(new CompareEntry
            {
                Name = $"fichier-{i:000}.txt", Parent = folder, State = CompareState.LeftOnly,
                LeftSize = 1000, LeftDate = new DateTime(2026, 1, 1),
            });
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, [folder]);
        Dispatcher.UIThread.RunJobs();
    }

    private static FileTransfer Copied(int i) => new($"Gros/fichier-{i:000}.txt", SyncAction.CopyToRight);

    private void MarkDone(params FileTransfer[] files)
    {
        _view.MarkDone(files);
        Dispatcher.UIThread.RunJobs();
    }

    private void StartRun()
    {
        _view.SetReadOnly(true);
        Dispatcher.UIThread.RunJobs();
    }

    private void ScrollByHand(double y)
    {
        Scroller.Offset = new Vector(0, y);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Run_FilesProcessedElsewhere_GridStays()
    {
        StartRun();

        MarkDone(Copied(200));
        MarkDone(Copied(450));
        MarkDone(Copied(30));

        Assert.Equal(0, Scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void Run_UserScrolled_GridStaysThere()
    {
        StartRun();
        var offset = 300 * CompareRowWindow.RowPitch;
        ScrollByHand(offset);

        MarkDone(Copied(10));
        MarkDone(Copied(480));

        Assert.Equal(offset, Scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void Resume_GridStays()
    {
        // A first run stopped after file 300, then the user scrolled back to the top
        StartRun();
        MarkDone([.. Enumerable.Range(1, 300).Select(Copied)]);
        _view.SetReadOnly(false);
        ScrollByHand(0);

        StartRun();

        Assert.Equal(0, Scroller.Offset.Y);
    }

    [AvaloniaFact]
    public void Run_UserScrollsToTheFilesProcessed_RowsBuilt()
    {
        StartRun();
        MarkDone(Copied(450));

        ScrollByHand(440 * CompareRowWindow.RowPitch);

        Assert.NotNull(Row("fichier-450.txt"));
    }
}
