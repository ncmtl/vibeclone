using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

/// <summary>Cells of one side of a preview row: name (arrow, badge, struck through, dash), size and date.</summary>
public class CompareSideCellsTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0);

    private static CompareEntry File(string name, CompareState state, long leftSize = 100, long rightSize = 90) => new()
    {
        Name = name, State = state, Action = SyncAction.CopyToRight, DefaultAction = SyncAction.CopyToRight,
        LeftSize = state == CompareState.RightOnly ? null : leftSize,
        LeftDate = state == CompareState.RightOnly ? null : Day,
        RightSize = state == CompareState.LeftOnly ? null : rightSize,
        RightDate = state == CompareState.LeftOnly ? null : Day.AddDays(-3),
    };

    private static CompareEntry Folder(params CompareEntry[] children)
    {
        var folder = new CompareEntry { Name = "Docs", IsFolder = true };
        foreach (var child in children)
        {
            child.Parent = folder;
            folder.Children.Add(child);
        }
        return folder;
    }

    private readonly List<CompareEntry> _toggled = new();

    /// <summary>Cells of a side, from column 0, by column.</summary>
    private Dictionary<int, Control> Cells(CompareEntry entry, CompareSide side)
    {
        var grid = new Grid();
        new CompareSideCells(side, 0, _toggled.Add).Update(grid, entry, side == CompareSide.Left ? @"C:\Src" : @"D:\Dst");
        return grid.Children.ToDictionary(Grid.GetColumn);
    }

    private static DockPanel NameCell(Dictionary<int, Control> cells) => (DockPanel)cells[0];

    /// <summary>The name (or dash) of a name cell: its last text.</summary>
    private static TextBlock Name(Dictionary<int, Control> cells) => NameCell(cells).Children.OfType<TextBlock>().Last();

    [AvaloniaFact]
    public void PresentFile_NameSizeDate_FullPathInTheTooltip()
    {
        var cells = Cells(File("a.txt", CompareState.LeftNewer), CompareSide.Left);

        Assert.Equal("a.txt", Name(cells).Text);
        Assert.Equal("100 o", ((TextBlock)cells[1]).Text);
        Assert.Equal(CompareFormat.FullDate(Day), ToolTip.GetTip(cells[2]));
        Assert.Contains("Src", JobDisplayTip(NameCell(cells)));
    }

    [AvaloniaFact]
    public void NewerSide_DateInBold_TheOtherNot()
    {
        var file = File("a.txt", CompareState.LeftNewer);

        Assert.Equal(FontWeight.SemiBold, ((TextBlock)Cells(file, CompareSide.Left)[2]).FontWeight);
        Assert.Equal(FontWeight.Normal, ((TextBlock)Cells(file, CompareSide.Right)[2]).FontWeight);
    }

    [AvaloniaFact]
    public void NewerSide_NoLongerBoldOnceARunMadeThemEqual()
    {
        var file = File("a.txt", CompareState.LeftNewer);
        file.MarkDone(SyncAction.CopyToRight);

        Assert.Equal(FontWeight.Normal, ((TextBlock)Cells(file, CompareSide.Left)[2]).FontWeight);
    }

    // ------------------------------------------------------------------ Reused for another entry (row scrolled out)

    [AvaloniaFact]
    public void Reused_PresentThenMissing_SizeAndDateRemoved_Dash()
    {
        var grid = new Grid();
        var cells = new CompareSideCells(CompareSide.Right, 0, _toggled.Add);
        cells.Update(grid, File("a.txt", CompareState.LeftNewer), @"D:\Dst");
        var name = (DockPanel)grid.Children.Single(c => Grid.GetColumn(c) == 0);

        cells.Update(grid, File("b.txt", CompareState.LeftOnly), @"D:\Dst");

        Assert.Same(name, Assert.Single(grid.Children));
        Assert.Equal("—", name.Children.OfType<TextBlock>().Last().Text);
        Assert.Equal("Absent de la destination", ToolTip.GetTip(name));
    }

    [AvaloniaFact]
    public void Reused_MissingThenPresent_SameControls_NewTexts()
    {
        var grid = new Grid();
        var cells = new CompareSideCells(CompareSide.Right, 0, _toggled.Add);
        cells.Update(grid, File("a.txt", CompareState.LeftNewer, rightSize: 90), @"D:\Dst");
        var before = grid.Children.ToList();
        cells.Update(grid, File("b.txt", CompareState.LeftOnly), @"D:\Dst");

        cells.Update(grid, File("c.txt", CompareState.LeftNewer, rightSize: 2048), @"D:\Dst");

        // The controls are the first ones (nothing built again), showing the new file
        Assert.Equal(before.ToHashSet(), grid.Children.ToHashSet());
        var byColumn = grid.Children.ToDictionary(Grid.GetColumn);
        Assert.Equal("c.txt", Name(byColumn).Text);
        Assert.Equal("2 Ko", ((TextBlock)byColumn[1]).Text);
        Assert.Null(NameCell(byColumn).Background);
    }

    [AvaloniaFact]
    public void Reused_FolderThenFile_NoArrowNorBadge_NotBold()
    {
        var grid = new Grid();
        var cells = new CompareSideCells(CompareSide.Left, 0, _toggled.Add);
        cells.Update(grid, Folder(File("a.txt", CompareState.LeftNewer)), @"C:\Src");

        cells.Update(grid, File("b.txt", CompareState.LeftNewer), @"C:\Src");

        var byColumn = grid.Children.ToDictionary(Grid.GetColumn);
        Assert.Empty(NameCell(byColumn).GetLogicalDescendants().OfType<Button>());
        Assert.Empty(NameCell(byColumn).Children.OfType<Border>());
        Assert.Equal(FontWeight.Normal, Name(byColumn).FontWeight);
        Assert.Equal(FontStyle.Normal, ((TextBlock)byColumn[1]).FontStyle);
        Assert.Equal(CompareFormat.FullDate(Day), ToolTip.GetTip(byColumn[2]));
    }

    [AvaloniaFact]
    public void Reused_DeletedThenPresent_NoLongerStruckThrough()
    {
        var grid = new Grid();
        var cells = new CompareSideCells(CompareSide.Right, 0, _toggled.Add);
        var deleted = File("old.txt", CompareState.RightOnly);
        deleted.MarkDone(SyncAction.DeleteRight);
        cells.Update(grid, deleted, @"D:\Dst");

        cells.Update(grid, File("b.txt", CompareState.LeftNewer), @"D:\Dst");

        var name = Name(grid.Children.ToDictionary(Grid.GetColumn));
        Assert.Null(name.TextDecorations);
        Assert.Equal(1, name.Opacity);
    }

    [AvaloniaFact]
    public void Reused_FoldArrow_CallsBackWithTheNewFolder()
    {
        var grid = new Grid();
        var cells = new CompareSideCells(CompareSide.Left, 0, _toggled.Add);
        cells.Update(grid, Folder(File("a.txt", CompareState.LeftNewer)), @"C:\Src");
        var other = Folder(File("b.txt", CompareState.LeftNewer));
        cells.Update(grid, other, @"C:\Src");

        grid.GetLogicalDescendants().OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal([other], _toggled);
    }

    [AvaloniaFact]
    public void Missing_DashWithATooltip_NoSizeNorDate()
    {
        var cells = Cells(File("a.txt", CompareState.LeftOnly), CompareSide.Right);

        Assert.Equal("—", Name(cells).Text);
        Assert.Equal("Absent de la destination", ToolTip.GetTip(NameCell(cells)));
        Assert.Single(cells);
    }

    [AvaloniaFact]
    public void DeletedByARun_NameStruckThroughAndDimmed_NoSizeNorDate()
    {
        var file = File("old.txt", CompareState.RightOnly);
        file.MarkDone(SyncAction.DeleteRight);

        var cells = Cells(file, CompareSide.Right);

        var name = Name(cells);
        Assert.Equal("old.txt", name.Text);
        Assert.Equal(TextDecorations.Strikethrough, name.TextDecorations);
        Assert.True(name.Opacity < 1);
        Assert.Equal(CompareActionDisplay.DeletedTip(left: false), ToolTip.GetTip(NameCell(cells)));
        Assert.Single(cells);
    }

    [AvaloniaFact]
    public void Folder_NameWithASlash_ArrowButtonOnTheSource_GlyphOnTheDestination()
    {
        var folder = Folder(File("a.txt", CompareState.LeftNewer));

        var left = Cells(folder, CompareSide.Left);
        var right = Cells(folder, CompareSide.Right);

        Assert.Equal("Docs/", Name(left).Text);
        Assert.Equal(FontWeight.SemiBold, Name(left).FontWeight);
        Assert.Equal("▾", NameCell(left).Children.OfType<Button>().Single().Content);
        Assert.Empty(NameCell(right).Children.OfType<Button>());
        Assert.Equal("▾", NameCell(right).Children.OfType<TextBlock>().First().Text);
    }

    [AvaloniaFact]
    public void FoldArrowClicked_CallsBackWithTheFolder()
    {
        var folder = Folder(File("a.txt", CompareState.LeftNewer));

        NameCell(Cells(folder, CompareSide.Left)).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Same(folder, Assert.Single(_toggled));
    }

    [AvaloniaFact]
    public void Folder_BadgeOfDifferences_OnTheSourceSideOnly()
    {
        var folder = Folder(File("a.txt", CompareState.LeftNewer), File("b.txt", CompareState.Equal));

        var badge = NameCell(Cells(folder, CompareSide.Left)).Children.OfType<Border>().Single();

        Assert.Equal("1", ((TextBlock)badge.Child!).Text);
        Assert.Empty(NameCell(Cells(folder, CompareSide.Right)).Children.OfType<Border>());
    }

    [AvaloniaFact]
    public void Folder_TotalSizeAndLatestDate_InItalics()
    {
        var folder = Folder(File("a.txt", CompareState.LeftNewer, leftSize: 100), File("b.txt", CompareState.LeftOnly, leftSize: 50));

        var cells = Cells(folder, CompareSide.Left);

        var size = (TextBlock)cells[1];
        Assert.Equal("150 o", size.Text);
        Assert.Equal(FontStyle.Italic, size.FontStyle);
        Assert.Equal("Taille totale des fichiers du dossier de ce côté", ToolTip.GetTip(size));
        Assert.Equal($"Fichier le plus récent : {CompareFormat.FullDate(Day)}", ToolTip.GetTip(cells[2]));
    }

    [AvaloniaFact]
    public void Depth_IndentsTheName()
    {
        var file = File("a.txt", CompareState.LeftNewer);
        Folder(file);

        Assert.True(NameCell(Cells(file, CompareSide.Left)).Margin.Left > NameCell(Cells(Folder(), CompareSide.Left)).Margin.Left);
    }

    /// <summary>Text of a name tooltip (the path with invisible break hints), without those hints.</summary>
    private static string JobDisplayTip(Control cell) =>
        ((string)ToolTip.GetTip(cell)!).Replace("\u2060", "").Replace("\u200B", "");
}
