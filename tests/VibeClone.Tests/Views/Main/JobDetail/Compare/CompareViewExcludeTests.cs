using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: "Exclure" in the right-click menu of a row, and the preview dropping what an exclusion leaves out.</summary>
public class CompareViewExcludeTests : CompareViewTestBase
{
    protected override SyncMode Mode => SyncMode.Sync;

    internal static List<MenuItem> ExcludeItems(Border row) =>
        ((MenuFlyout)row.ContextFlyout!).Items.OfType<MenuItem>().Single(i => (i.Header as string) == CompareExcludeMenu.Header)
            .Items.OfType<MenuItem>().ToList();

    private int Counter(string labelName) => int.Parse(_view.FindControl<TextBlock>(labelName)!.Text!);

    [AvaloniaFact]
    public void ExcludeItemClicked_ViewReportsIt()
    {
        var requested = new List<ExcludePattern>();
        _view.ExcludeRequested.Subscribe(requested.Add);

        ExcludeItems(Row("maquette.png"))[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Equal([new ExcludePattern(ExcludeKind.File, "Projets/VibeClone/maquette.png")], requested);
    }

    [AvaloniaFact]
    public void Exclude_RowsGo_CountersFollow()
    {
        var toRight = Counter("lblPreviewToRight");
        Assert.Contains("facture-novembre.pdf", RowNames());

        _view.Exclude(new ExcludePattern(ExcludeKind.Extension, "pdf"));
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(RowNames(), n => n.EndsWith(".pdf"));
        Assert.DoesNotContain("Factures", RowNames());
        Assert.Contains("maquette.png", RowNames());
        // facture-novembre.pdf and facture-decembre.pdf were copied to the destination
        Assert.Equal(toRight - 2, Counter("lblPreviewToRight"));
        AssertVisibleRowsAlternate();
    }

    [AvaloniaFact]
    public void Exclude_Folder_ItsRowsGo()
    {
        _view.Exclude(new ExcludePattern(ExcludeKind.Folder, "Projets/VibeClone"));
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("VibeClone", RowNames());
        Assert.DoesNotContain("maquette.png", RowNames());
        Assert.Contains("ancien-projet.zip", RowNames());
    }

    [AvaloniaFact]
    public void Running_NoExcludeMenu()
    {
        _view.SetReadOnly(true);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(Row("maquette.png").ContextFlyout);
    }
}

/// <summary>A bidirectional preview is read-only for the actions, but its files can still be excluded (not while a run goes).</summary>
public class CompareViewExcludeBisyncTests : CompareViewTestBase
{
    private static List<MenuItem> ExcludeItems(Border row) => CompareViewExcludeTests.ExcludeItems(row);

    [AvaloniaFact]
    public void Bisync_ExcludeMenu_RowsGo()
    {
        var requested = new List<ExcludePattern>();
        _view.ExcludeRequested.Subscribe(requested.Add);

        ExcludeItems(Row("maquette.png"))[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        _view.Exclude(Assert.Single(requested));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new ExcludePattern(ExcludeKind.Extension, "png"), requested[0]);
        Assert.DoesNotContain("maquette.png", RowNames());
        Assert.Contains("notes.md", RowNames());
    }

    [AvaloniaFact]
    public void BisyncRunning_NoMenu()
    {
        _view.SetReadOnly(true);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(Row("maquette.png").ContextFlyout);

        _view.SetReadOnly(false);
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(Row("maquette.png").ContextFlyout);
    }
}
