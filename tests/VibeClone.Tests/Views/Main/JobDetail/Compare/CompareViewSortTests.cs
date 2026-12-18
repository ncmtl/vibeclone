using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: sorting by clicking the column headers.</summary>
public class CompareViewSortTests : CompareViewTestBase
{
    private static List<string> Subset(List<string> names, params string[] wanted) => names.Where(wanted.Contains).ToList();

    [AvaloniaFact]
    public void Sort_DefaultByName_FoldersFirst_ArrowOnSource()
    {
        ShowEqualFiles();
        var names = RowNames();

        Assert.Equal(["Ancien/", "Factures/", "Notes/", "Projets/", "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg"],
            Subset(names, "Ancien/", "Factures/", "Notes/", "Projets/", "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg"));
        Assert.Equal("Source ▲", _view.FindControl<TextBlock>("lblSortLeftName")!.Text);
        Assert.Equal("Taille", _view.FindControl<TextBlock>("lblSortLeftSize")!.Text);
    }

    [AvaloniaFact]
    public void Sort_ClickName_Reverses()
    {
        ShowEqualFiles();
        ClickHeader("lblSortLeftName");

        Assert.Equal(["Projets/", "Notes/", "Factures/", "Ancien/", "Photo identité.jpg", "CV.pdf", "Budget 2026.xlsx"],
            Subset(RowNames(), "Ancien/", "Factures/", "Notes/", "Projets/", "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg"));
        Assert.Equal("Source ▼", _view.FindControl<TextBlock>("lblSortLeftName")!.Text);
    }

    [AvaloniaFact]
    public void Sort_ClickSourceSize_LargestFirst_FilesStayInTheirFolder()
    {
        ShowEqualFiles();
        ClickHeader("lblSortLeftSize");

        var names = RowNames();
        // Root files: Photo identité.jpg 2.4 MB, CV.pdf 180 KB, Budget 2026.xlsx 86 KB
        Assert.Equal(["Photo identité.jpg", "CV.pdf", "Budget 2026.xlsx"], Subset(names, "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg"));
        // Inside Projets/VibeClone: maquette.png, notes.md (in the source), README.md
        Assert.Equal(["maquette.png", "notes.md", "README.md"], Subset(names, "notes.md", "README.md", "maquette.png"));
        Assert.True(names.IndexOf("VibeClone/") < names.IndexOf("maquette.png"));
        Assert.True(names.IndexOf("Projets/") < names.IndexOf("VibeClone/"));
        Assert.Equal("Taille ▼", _view.FindControl<TextBlock>("lblSortLeftSize")!.Text);
        Assert.Equal("Source", _view.FindControl<TextBlock>("lblSortLeftName")!.Text);
    }

    [AvaloniaFact]
    public void Sort_ClickDestinationDate_MostRecentFirst()
    {
        ShowEqualFiles();
        ClickHeader("lblSortRightDate");

        // Notes/ in the destination: todo.txt 15 h ago, réunions.md 2 days ago, idées.md 40 days ago
        Assert.Equal(["todo.txt", "réunions.md", "idées.md"], Subset(RowNames(), "réunions.md", "todo.txt", "idées.md"));
        Assert.Equal("Modifié ▼", _view.FindControl<TextBlock>("lblSortRightDate")!.Text);
    }

    [AvaloniaFact]
    public void Sort_QuickSecondClick_ReversesAgain()
    {
        // Two clicks in a row make a double tap: both must count.
        ClickHeader("lblSortLeftName");
        ClickHeader("lblSortLeftName");

        Assert.Equal("Source ▲", _view.FindControl<TextBlock>("lblSortLeftName")!.Text);
    }

    [AvaloniaFact]
    public void Sort_StripesFollowTheNewOrder()
    {
        MoveMouseAway();
        ClickHeader("lblSortLeftSize");
        MoveMouseAway();

        AssertVisibleRowsAlternate();
    }

    [AvaloniaFact]
    public void Sort_KeptForTheNextComparison()
    {
        ShowEqualFiles();
        ClickHeader("lblSortLeftSize");

        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Sync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Photo identité.jpg", "CV.pdf", "Budget 2026.xlsx"], Subset(RowNames(), "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg"));
        Assert.Equal("Taille ▼", _view.FindControl<TextBlock>("lblSortLeftSize")!.Text);
    }

    [AvaloniaFact]
    public void Sort_ClickNearTheDateHandle_ResizesWithoutSorting()
    {
        var before = RowNames();

        Drag(Handles[1], 0);

        Assert.Equal(before, RowNames());
        Assert.Equal("Modifié", _view.FindControl<TextBlock>("lblSortLeftDate")!.Text);
    }
}
