using Avalonia.Controls;
using Avalonia.LogicalTree;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main;

/// <summary>Shared helpers of the MainView preview tests: the rows of the Aperçu grid.</summary>
public abstract class MainViewPreviewTestBase : MainViewTestBase
{
    protected Panel CompareRows => Find<Panel>(Find<CompareView>(JobDetail, "ctlCompare"), "pnlCompare");

    /// <summary>Rows of the preview made equal by a run: "=" with the tooltip saying what the run did.</summary>
    protected int DoneRows() => CompareRows.Children.Count(r =>
        r.GetLogicalDescendants().OfType<Border>().Any(b => b.Child is TextBlock { Text: "=" } && ToolTip.GetTip(b) is string tip && tip.EndsWith("par l'exécution")));

    /// <summary>The ← ○ → buttons of a file's row in the preview.</summary>
    protected List<Button> PreviewButtons(string fileName) =>
        CompareRows.Children.OfType<CompareRow>().Single(r => r.Entry.Name == fileName)
            .GetLogicalDescendants().OfType<Button>().Where(b => b.Content is "←" or "○" or "→").ToList();
}
