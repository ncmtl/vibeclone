using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: the state column (+ − ≠ ⚠).</summary>
public class CompareViewStateTests : CompareViewTestBase
{
    /// <summary>State icon of a row (column 3), with its tooltip; null when the row has none.</summary>
    private (string? Glyph, string? Tip)? StateIcon(string rowName)
    {
        var cell = RowGrid(rowName).Children.OfType<Border>().SingleOrDefault(c => Grid.GetColumn(c) == 3);
        return cell is null ? null : (((TextBlock)cell.Child!).Text, ToolTip.GetTip(cell) as string);
    }

    [AvaloniaFact]
    public void State_IconPerRow()
    {
        ShowEqualFiles();
        Assert.Equal(("+", "Présent uniquement dans la source"), StateIcon("maquette.png"));
        Assert.Equal(("−", "Présent uniquement dans la destination"), StateIcon("ancien-projet.zip"));
        Assert.Equal(("≠", "Modifié : plus récent dans la source"), StateIcon("notes.md"));
        Assert.Equal("⚠", StateIcon("todo.txt")?.Glyph);
        Assert.Null(StateIcon("README.md"));
    }

    [AvaloniaFact]
    public void State_Folders_OneSideOnlyOrConflicts()
    {
        Assert.Equal("−", StateIcon("Ancien/")?.Glyph);
        Assert.Equal(("⚠", "Contient 1 conflit"), StateIcon("Notes/"));
        Assert.Null(StateIcon("Projets/"));
    }

    [AvaloniaFact]
    public void State_ConflictNoLongerMarkedBesideTheNames()
    {
        var warnings = Row("todo.txt").GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Text == "⚠").ToList();

        Assert.Equal(3, Grid.GetColumn((Control)Assert.Single(warnings).Parent!));
    }

    [AvaloniaFact]
    public void State_BetweenSourceAndAction_HeaderAligned()
    {
        double Center(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, 0), _window)!.Value.X;
        var icon = RowGrid("notes.md").Children.OfType<Border>().Single(c => Grid.GetColumn(c) == 3);
        var header = _view.FindControl<Border>("pnlStateHeader")!;

        Assert.Equal(Center(header), Center(icon), precision: 0);
        Assert.Contains("conflit", (string)ToolTip.GetTip(header)!);
    }
}
