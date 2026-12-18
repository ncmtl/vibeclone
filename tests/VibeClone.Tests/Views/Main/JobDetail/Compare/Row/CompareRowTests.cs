using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

public class CompareRowTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0);

    private static CompareEntry File(string name, CompareState state, SyncAction action) => new()
    {
        Name = name, State = state, Action = action, DefaultAction = action,
        LeftSize = state == CompareState.RightOnly ? null : 100,
        LeftDate = state == CompareState.RightOnly ? null : Day,
        RightSize = state == CompareState.LeftOnly ? null : 100,
        RightDate = state == CompareState.LeftOnly ? null : Day,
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

    private static CompareRow Show(CompareEntry entry)
    {
        var row = new CompareRow(entry, @"C:\Src", @"D:\Dst");
        new Window { Content = row, Width = 1000, Height = 100 }.Show();
        row.Render(CompareColumnLayout.Default);
        return row;
    }

    private static List<Button> ActionButtons(CompareRow row) =>
        row.CellGrid!.Children.OfType<StackPanel>().Single(p => Grid.GetColumn(p) == CompareRow.ActionColumn)
            .Children.OfType<Button>().ToList();

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Items of the row's right-click menu (none: no menu).</summary>
    private static List<object?> MenuItems(CompareRow row) => row.ContextFlyout is MenuFlyout menu ? [.. menu.Items] : [];

    /// <summary>"Rétablir …" of the right-click menu, null if the menu does not have it.</summary>
    private static MenuItem? ResetItem(CompareRow row) =>
        MenuItems(row).OfType<MenuItem>().SingleOrDefault(i => i.Header is string h && h.StartsWith("Rétablir"));

    /// <summary>Items of the "Exclure" submenu (empty: no such submenu).</summary>
    private static List<MenuItem> ExcludeItems(CompareRow row) =>
        MenuItems(row).OfType<MenuItem>().SingleOrDefault(i => (i.Header as string) == CompareExcludeMenu.Header)?.Items.OfType<MenuItem>().ToList() ?? [];

    [AvaloniaFact]
    public void Render_StyledAsCompareRow_FixedPitch()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Contains("compareRow", row.Classes);
        Assert.Equal(CompareRowWindow.RowPitch, row.Height);
        Assert.Equal(new ColumnDefinitions(CompareColumnLayout.Default.Definitions).Count, row.CellGrid!.ColumnDefinitions.Count);
    }

    [AvaloniaFact]
    public void Render_NamesOnBothSides_DashWhereMissing()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        var texts = row.CellGrid!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

        Assert.Contains("a.txt", texts);
        Assert.Contains("—", texts);
    }

    [AvaloniaFact]
    public void Render_EqualFile_NoButtons()
    {
        var row = Show(File("a.txt", CompareState.Equal, SyncAction.None));

        Assert.Empty(row.CellGrid!.GetVisualDescendants().OfType<Button>());
        Assert.Contains(row.CellGrid!.Children.OfType<TextBlock>(), t => t.Text == "=" && Grid.GetColumn(t) == CompareRow.ActionColumn);
    }

    [AvaloniaFact]
    public void Render_EqualFolder_EqualSignLikeAFile()
    {
        var folder = Folder(File("a.txt", CompareState.Equal, SyncAction.None), File("b.txt", CompareState.Equal, SyncAction.None));
        var fileMark = Show(File("a.txt", CompareState.Equal, SyncAction.None)).CellGrid!.Children.OfType<TextBlock>()
            .Single(t => Grid.GetColumn(t) == CompareRow.ActionColumn);

        var mark = Show(folder).CellGrid!.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == CompareRow.ActionColumn);

        Assert.Equal("=", mark.Text);
        Assert.Equal((fileMark.FontSize, fileMark.Opacity), (mark.FontSize, mark.Opacity));
    }

    [AvaloniaFact]
    public void Render_ChangedFile_ThreeButtonsLeftSkipRight()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Equal(["←", "○", "→"], ActionButtons(row).Select(b => (string)b.Content!));
    }

    [AvaloniaFact]
    public void Render_StateIconInStateColumn()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        var cell = row.CellGrid!.Children.OfType<Border>().Single(b => Grid.GetColumn(b) == CompareRow.StateColumn);
        Assert.Equal("+", ((TextBlock)cell.Child!).Text);
    }

    [AvaloniaFact]
    public void ButtonClick_RequestsThatDirectionForTheFile()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        var row = Show(file);
        var requests = new List<CompareActionRequest>();
        row.ActionsRequested.Subscribe(requests.Add);

        Click(ActionButtons(row)[1]);

        var request = Assert.Single(requests);
        Assert.Equal(ActionDirection.Skip, request.Direction);
        Assert.Equal([file], request.Files);
        // The row does not change the entry itself: the view does.
        Assert.Equal(SyncAction.CopyToRight, file.Action);
    }

    [AvaloniaFact]
    public void FolderButtonClick_RequestsForItsChangedFilesOnly()
    {
        var changed = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        var folder = Folder(changed, File("b.txt", CompareState.Equal, SyncAction.None));
        var row = Show(folder);
        var requests = new List<CompareActionRequest>();
        row.ActionsRequested.Subscribe(requests.Add);

        Click(ActionButtons(row)[0]);

        Assert.Equal([changed], Assert.Single(requests).Files);
    }

    [AvaloniaFact]
    public void FoldArrowClick_RaisesFolderToggled()
    {
        var folder = Folder(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        var row = Show(folder);
        var toggled = new List<CompareEntry>();
        row.FolderToggled.Subscribe(toggled.Add);

        var arrow = row.CellGrid!.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "▾");
        Click(arrow);

        Assert.Equal([folder], toggled);
    }

    [AvaloniaFact]
    public void ResetMenu_OnlyWhenChanged_RequestsDefault()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        var row = Show(file);
        Assert.Null(ResetItem(row));

        file.Action = SyncAction.Skip;
        row.Render(CompareColumnLayout.Default);
        var requests = new List<CompareActionRequest>();
        row.ActionsRequested.Subscribe(requests.Add);
        var reset = ResetItem(row)!;
        reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Equal("Rétablir l'action par défaut", reset.Header);
        Assert.Null(Assert.Single(requests).Direction);
    }

    // ------------------------------------------------------------------ Right-click menu: Exclure

    [AvaloniaFact]
    public void File_ExcludeMenu_ItselfItsNameItsExtension()
    {
        var file = File("photo.jpg", CompareState.LeftOnly, SyncAction.CopyToRight);
        Folder(file);
        var row = Show(file);

        var items = ExcludeItems(row);

        Assert.Equal(ExcludePattern.For("Docs/photo.jpg"), items.Select(i => (ExcludePattern)i.Tag!));
        var texts = items.Select(i => ((StackPanel)i.Header!).Children.OfType<TextBlock>().Select(t => t.Text).ToList()).ToList();
        Assert.Equal(
            [
                ["Ce fichier uniquement", "/Docs/photo.jpg"],
                ["Tous les fichiers nommés « photo.jpg »", "photo.jpg"],
                ["Tous les fichiers .jpg", "*.jpg"],
            ],
            texts);
        Assert.Contains("/Docs/photo.jpg", (string)ToolTip.GetTip(items[0])!);
    }

    [AvaloniaFact]
    public void Folder_ExcludeMenu_ItselfItsName()
    {
        var row = Show(Folder(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight)));

        Assert.Equal(
            [new ExcludePattern(ExcludeKind.Folder, "Docs"), new ExcludePattern(ExcludeKind.FolderName, "Docs")],
            ExcludeItems(row).Select(i => (ExcludePattern)i.Tag!));
    }

    [AvaloniaFact]
    public void EqualFile_ExcludeMenuToo()
    {
        var row = Show(File("pareil.txt", CompareState.Equal, SyncAction.None));

        Assert.Equal(3, ExcludeItems(row).Count);
    }

    [AvaloniaFact]
    public void ExcludeItemClicked_RaisesExcludeRequested()
    {
        var row = Show(File("photo.jpg", CompareState.LeftOnly, SyncAction.CopyToRight));
        var requested = new List<ExcludePattern>();
        row.ExcludeRequested.Subscribe(requested.Add);

        ExcludeItems(row)[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Equal([new ExcludePattern(ExcludeKind.Extension, "jpg")], requested);
    }

    [AvaloniaFact]
    public void ChangedAction_ResetThenExclude()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        file.Action = SyncAction.Skip;
        var row = Show(file);

        var items = MenuItems(row);
        Assert.Equal(3, items.Count);
        Assert.Same(ResetItem(row), items[0]);
        Assert.IsType<Separator>(items[1]);
        Assert.Equal(CompareExcludeMenu.Header, ((MenuItem)items[2]!).Header);
    }

    [AvaloniaFact]
    public void ReadOnly_ExcludeButNoReset()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        file.Action = SyncAction.Skip;
        var row = new CompareRow(file, @"C:\Src", @"D:\Dst") { IsReadOnly = true };
        new Window { Content = row, Width = 1000, Height = 100 }.Show();
        row.Render(CompareColumnLayout.Default);

        Assert.Null(ResetItem(row));
        Assert.Equal(CompareExcludeMenu.Header, ((MenuItem)Assert.Single(MenuItems(row))!).Header);
    }

    [AvaloniaFact]
    public void ReadOnlyAndCannotExclude_NoMenu()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        file.Action = SyncAction.Skip;
        var row = new CompareRow(file, @"C:\Src", @"D:\Dst") { IsReadOnly = true, CanExclude = false };
        new Window { Content = row, Width = 1000, Height = 100 }.Show();
        row.Render(CompareColumnLayout.Default);

        Assert.Null(row.ContextFlyout);
    }

    [AvaloniaFact]
    public void CannotExclude_ResetOnly()
    {
        var file = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        file.Action = SyncAction.Skip;
        var row = new CompareRow(file, @"C:\Src", @"D:\Dst") { CanExclude = false };
        new Window { Content = row, Width = 1000, Height = 100 }.Show();
        row.Render(CompareColumnLayout.Default);

        Assert.Same(ResetItem(row), Assert.Single(MenuItems(row)));
    }

    [AvaloniaFact]
    public void AtRest_OnlySelectedButtonVisibleAndClickable()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        var buttons = ActionButtons(row);
        Assert.Equal([0d, 0d, 1d], buttons.Select(b => b.Opacity));
        Assert.Equal([false, false, true], buttons.Select(b => b.IsHitTestVisible));
    }

    [AvaloniaFact]
    public void SetColumns_KeepsCellsChangesWidths()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        var grid = row.CellGrid!;
        var wider = CompareColumnLayout.Default.Resize(CompareColumn.Size, 40, 1000);

        row.SetColumns(wider);

        Assert.Same(grid, row.CellGrid);
        Assert.Equal(new ColumnDefinitions(wider.Definitions)[1].Width, grid.ColumnDefinitions[1].Width);
    }

    // ------------------------------------------------------------------ Reused for another entry (row scrolled out)

    /// <summary>Gives the row another entry and draws it, as the view does when the row scrolls out.</summary>
    private static void Rebind(CompareRow row, CompareEntry entry)
    {
        row.Bind(entry);
        row.Render(CompareColumnLayout.Default);
    }

    [AvaloniaFact]
    public void Bind_AnotherFile_SameControls_NewEntryShown()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        var grid = row.CellGrid!;
        var buttons = ActionButtons(row);
        var other = File("b.txt", CompareState.RightOnly, SyncAction.DeleteRight);

        Rebind(row, other);

        Assert.Same(other, row.Entry);
        Assert.Same(grid, row.CellGrid);
        Assert.Equal(buttons, ActionButtons(row));
        var texts = grid.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("b.txt", texts);
        Assert.DoesNotContain("a.txt", texts);
        // The selected button is the new file's action (→ deletes from the destination)
        Assert.Equal([0d, 0d, 1d], buttons.Select(b => b.Opacity));
        Assert.Equal(CompareActionDisplay.DeleteColor, ((ISolidColorBrush)buttons[2].Background!).Color);
    }

    [AvaloniaFact]
    public void Bind_ButtonsActOnTheNewEntry()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        var requests = new List<CompareActionRequest>();
        row.ActionsRequested.Subscribe(requests.Add);
        var other = File("b.txt", CompareState.LeftOnly, SyncAction.CopyToRight);

        Rebind(row, other);
        Click(ActionButtons(row)[1]);

        Assert.Equal([other], Assert.Single(requests).Files);
    }

    [AvaloniaFact]
    public void Bind_ChangedThenEqual_EqualSignInsteadOfButtons_NoStateIcon()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Rebind(row, File("b.txt", CompareState.Equal, SyncAction.None));

        Assert.Empty(row.CellGrid!.Children.OfType<StackPanel>());
        Assert.Contains(row.CellGrid!.Children.OfType<TextBlock>(), t => t.Text == "=" && Grid.GetColumn(t) == CompareRow.ActionColumn);
        Assert.DoesNotContain(row.CellGrid!.Children, c => Grid.GetColumn(c) == CompareRow.StateColumn);
    }

    [AvaloniaFact]
    public void Bind_EqualThenChanged_ButtonsBack()
    {
        var row = Show(File("a.txt", CompareState.Equal, SyncAction.None));

        Rebind(row, File("b.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Equal(3, ActionButtons(row).Count);
        Assert.Single(row.CellGrid!.Children, c => Grid.GetColumn(c) == CompareRow.ActionColumn);
    }

    [AvaloniaFact]
    public void Bind_ConflictThenNew_StateGlyphNoLongerAmber()
    {
        var row = Show(File("a.txt", CompareState.Conflict, SyncAction.Skip));
        var glyph = (TextBlock)row.CellGrid!.Children.OfType<Border>().Single(b => Grid.GetColumn(b) == CompareRow.StateColumn).Child!;
        var amber = glyph.Foreground;

        Rebind(row, File("b.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Equal("+", glyph.Text);
        Assert.NotEqual(amber, glyph.Foreground);
    }

    [AvaloniaFact]
    public void Bind_OverriddenThenNot_NoMarkerNorResetMenu()
    {
        var changed = File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight);
        changed.Action = SyncAction.Skip;
        var row = Show(changed);
        Assert.NotNull(ResetItem(row));

        Rebind(row, File("b.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Null(ResetItem(row));
        Assert.DoesNotContain(row.CellGrid!.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "✎");
    }

    [AvaloniaFact]
    public void Bind_DropsTheTransferBar()
    {
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        row.SetTransfer(new CompareTransfer(250, 1_000, SyncAction.CopyToRight, 1));
        Assert.NotNull(row.TransferBar);

        Rebind(row, File("b.txt", CompareState.LeftOnly, SyncAction.CopyToRight));

        Assert.Null(row.Transfer);
        Assert.Null(row.TransferBar);
        Assert.Empty(row.CellGrid!.Children.OfType<CompareTransferBar>());
    }

    [AvaloniaFact]
    public void TransferBar_AboveTheCells()
    {
        // Cells come and go behind the bar as the row is reused: it stays on top whatever their order
        var row = Show(File("a.txt", CompareState.LeftOnly, SyncAction.CopyToRight));
        row.SetTransfer(new CompareTransfer(250, 1_000, SyncAction.CopyToRight, 1));

        Assert.True(row.TransferBar!.ZIndex > row.CellGrid!.Children.Where(c => c != row.TransferBar).Max(c => c.ZIndex));
    }

    // ------------------------------------------------------------------ Empty folders

    private static CompareEntry EmptyFolder(SyncAction action)
    {
        var folder = new CompareEntry
        {
            Name = "vide", IsFolder = true, ListedOnLeft = true, State = CompareState.LeftOnly,
            Action = action, DefaultAction = SyncAction.CopyToRight,
        };
        return folder;
    }

    [AvaloniaFact]
    public void EmptyFolderOnOneSide_ItsOwnButtons_CreateTooltip()
    {
        var folder = EmptyFolder(SyncAction.CopyToRight);
        var row = Show(folder);
        var requests = new List<CompareActionRequest>();
        row.ActionsRequested.Subscribe(requests.Add);

        var buttons = ActionButtons(row);
        Assert.Equal(3, buttons.Count);
        Assert.StartsWith("Créer dans la destination", (string)ToolTip.GetTip(buttons[2])!);

        Click(buttons[1]);
        Assert.Equal([folder], Assert.Single(requests).Files);
    }

    [AvaloniaFact]
    public void EmptyFolderChanged_MarkerAndResetMenu()
    {
        var row = Show(EmptyFolder(SyncAction.Skip));

        var panel = row.CellGrid!.Children.OfType<StackPanel>().Single(p => Grid.GetColumn(p) == CompareRow.ActionColumn);
        Assert.Contains(panel.Children.OfType<TextBlock>(), t => t.Text == "✎");
        var reset = ResetItem(row)!;
        Assert.Equal(CompareActionDisplay.ResetMenuHeader(isFolder: false), reset.Header);
    }

    [AvaloniaFact]
    public void EmptyFolderCreatedByARun_EqualSignWithWhatWasDone()
    {
        var folder = EmptyFolder(SyncAction.CopyToRight);
        folder.MarkDone(SyncAction.CopyToRight);
        var row = Show(folder);

        var mark = row.CellGrid!.Children.OfType<Control>().Single(c => Grid.GetColumn(c) == CompareRow.ActionColumn);
        Assert.Equal("Créé dans la destination par l'exécution", ToolTip.GetTip(mark));
        Assert.IsNotType<StackPanel>(mark); // no buttons
    }
}
