using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: the counter cards, which filter the rows by action.</summary>
public class CompareViewCardsTests : CompareViewTestBase
{
    private Border Card(string name) => _view.FindControl<Border>(name)!;

    private void ClickCard(string name)
    {
        var center = CenterInWindow(Card(name));
        _window.MouseDown(center, MouseButton.Left);
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Card_ShowsOnlyItsFiles_AndIsMarked()
    {
        // Sample tree, bidirectional job: only todo.txt (a conflict) is skipped
        ClickCard("cardSkip");

        Assert.Equal(["Notes/", "todo.txt"], RowNames());
        Assert.Contains("selected", Card("cardSkip").Classes);
        Assert.DoesNotContain("selected", Card("cardToRight").Classes);
    }

    [AvaloniaFact]
    public void Card_ClickedAgain_EverythingBack()
    {
        var before = RowNames();
        ClickCard("cardSkip");

        ClickCard("cardSkip");

        Assert.Equal(before, RowNames());
        Assert.DoesNotContain("selected", Card("cardSkip").Classes);
    }

    [AvaloniaFact]
    public void Card_AnotherCard_ReplacesTheFirst()
    {
        ClickCard("cardSkip");

        ClickCard("cardToLeft");

        Assert.Equal(["Ancien/", "brouillon-v1.docx", "brouillon-v2.docx", "Notes/", "réunions.md", "Projets/", "ancien-projet.zip"], RowNames());
        Assert.DoesNotContain("selected", Card("cardSkip").Classes);
        Assert.Contains("selected", Card("cardToLeft").Classes);
        AssertVisibleRowsAlternate();
    }

    [AvaloniaFact]
    public void Card_Transfer_CopiesBothWays()
    {
        ClickCard("cardTransfer");

        var names = RowNames();
        Assert.Contains("notes.md", names);
        Assert.Contains("réunions.md", names);
        Assert.DoesNotContain("todo.txt", names);
    }

    [AvaloniaFact]
    public void Card_Empty_Message()
    {
        ClickCard("cardDelete");

        Assert.Empty(RowNames());
        Assert.True(NoMatch.IsVisible);
        Assert.Equal("Aucun fichier à supprimer.", NoMatch.Text);
    }

    [AvaloniaFact]
    public void Card_FileWhoseActionChanges_LeavesTheList()
    {
        ClickCard("cardToRight");
        Assert.Contains("notes.md", RowNames());

        // ○: notes.md is now skipped
        ActionButtons(Row("notes.md"))[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("notes.md", RowNames());
        Assert.Equal("4", _view.FindControl<TextBlock>("lblPreviewToRight")!.Text);
    }

    [AvaloniaFact]
    public void Card_CombinedWithSearch()
    {
        ClickCard("cardToRight");

        TypeSearch("facture");

        Assert.Equal(["Factures/", "2026/", "facture-decembre.pdf", "facture-novembre.pdf"], RowNames());
    }
}
