using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: changes badge, total size and latest date of the folder rows.</summary>
public class CompareViewFolderTotalsTests : CompareViewTestBase
{
    /// <summary>Changes badges of a row: number shown, tooltip, grid column.</summary>
    private List<(string? Count, string? Tip, int Column)> Badges(string rowName) =>
        RowGrid(rowName).GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("changesBadge"))
            .Select(b => (((TextBlock)b.Child!).Text, ToolTip.GetTip(b) as string, Grid.GetColumn((Control)b.Parent!))).ToList();

    /// <summary>Text of the cell of a row in a grid column (null when empty).</summary>
    private string? CellText(string rowName, int column) =>
        RowGrid(rowName).Children.OfType<TextBlock>().SingleOrDefault(t => Grid.GetColumn(t) == column)?.Text;

    [AvaloniaFact]
    public void Folder_ChangesBadge_OnTheSourceSide()
    {
        // Factures/: 2 new invoices of 248 and 251 KB copied to the destination, 4 equal ones
        Assert.Equal([("2", "2 fichiers différents · 499 Ko à transférer", 0)], Badges("Factures/"));
        // Notes/: réunions.md copied back (12 KB), todo.txt skipped
        Assert.Equal([("2", "2 fichiers différents · 12 Ko à transférer", 0)], Badges("Notes/"));
    }

    [AvaloniaFact]
    public void Folder_NoDifference_NoBadge()
    {
        ShowEqualFiles();
        Assert.Empty(Badges("2025/"));
    }

    [AvaloniaFact]
    public void Folder_MissingFromSource_BadgeOnTheDestinationSide()
    {
        Assert.Equal(5, Assert.Single(Badges("Ancien/")).Column);
    }

    [AvaloniaFact]
    public void Folder_ActionChanged_BadgeTipFollows()
    {
        // ○ on the folder: its files are skipped
        ActionButtons(Row("Factures/"))[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("2 fichiers différents · rien à transférer", Assert.Single(Badges("Factures/")).Tip);
    }

    [AvaloniaFact]
    public void Folder_TotalSizeAndLatestDateOnEachSide()
    {
        // Source: 6 invoices (1 473 KB); destination: the 4 equal ones (974 KB)
        Assert.Equal("1,5 Mo", CellText("Factures/", 1));
        Assert.Equal("974 Ko", CellText("Factures/", 6));
        Assert.StartsWith("il y a", CellText("Factures/", 2)); // facture-decembre.pdf, a day ago
        Assert.Equal(FontStyle.Italic, RowGrid("Factures/").Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 1).FontStyle);
    }

    [AvaloniaFact]
    public void Folder_MissingOnOneSide_NoTotalsThere()
    {
        Assert.Null(CellText("Ancien/", 1));
        Assert.Null(CellText("Ancien/", 2));
        Assert.Equal("97 Ko", CellText("Ancien/", 6));
    }
}
