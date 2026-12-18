using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: the name search box.</summary>
public class CompareViewSearchTests : CompareViewTestBase
{
    [AvaloniaFact]
    public void Search_ShowsMatchesWithTheirFolders()
    {
        TypeSearch("FACTURE");

        // Equal files are hidden (2025 invoices); the changed ones show with their folders
        Assert.Equal(["Factures/", "2026/", "facture-decembre.pdf", "facture-novembre.pdf"], RowNames());
        AssertVisibleRowsAlternate();
        Assert.False(NoMatch.IsVisible);
    }

    [AvaloniaFact]
    public void Search_AccentsIgnored_EqualFilesShownWhenNotHidden()
    {
        _view.FindControl<CheckBox>("chkHideEqual")!.IsChecked = false;
        TypeSearch("idee");

        Assert.Equal(["Notes/", "idées.md"], RowNames());
    }

    [AvaloniaFact]
    public void Search_UnfoldsFoldersHoldingResults()
    {
        _view.FindControl<Button>("btnCollapseAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        TypeSearch("notes.md");

        Assert.Equal(["Projets/", "VibeClone/", "notes.md"], RowNames());
        Assert.Contains(Row("Projets/").GetLogicalDescendants().OfType<Button>(), b => b.Content is "▾");
    }

    [AvaloniaFact]
    public void Search_NoMatch_MessageInsteadOfAnEmptyGrid()
    {
        TypeSearch("introuvable");

        Assert.Empty(RowNames());
        Assert.True(NoMatch.IsVisible);
        Assert.Equal("Aucun nom ne contient « introuvable » parmi les fichiers modifiés.", NoMatch.Text);
    }

    [AvaloniaFact]
    public void Search_Cleared_AllRowsBack()
    {
        var before = RowNames();
        TypeSearch("facture");

        SearchBox.Text = "";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, RowNames());
        Assert.False(NoMatch.IsVisible);
    }

    [AvaloniaFact]
    public void Search_KeptWhenSorting()
    {
        TypeSearch("facture");

        ClickHeader("lblSortLeftName");

        Assert.Equal(["Factures/", "2026/", "facture-novembre.pdf", "facture-decembre.pdf"], RowNames());
    }
}
