using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>
/// Preview grid: files processed by a run are equal now, they get the "=" of equal files (and folders)
/// in place of their action buttons, with a tooltip saying what the run did.
/// </summary>
public class CompareViewDoneTests : CompareViewTestBase
{
    private void MarkDone(params FileTransfer[] files)
    {
        _view.MarkDone(files);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The mark of a row made equal by a run: "=" with a tooltip (null if it has none).</summary>
    private static Border? DoneMark(Border row) =>
        row.GetLogicalDescendants().OfType<Border>().SingleOrDefault(b => b.Child is TextBlock { Text: "=" } && ToolTip.GetTip(b) is not null);

    private static readonly FileTransfer Notes = new("Projets/VibeClone/notes.md", SyncAction.CopyToRight);
    private static readonly FileTransfer Mockup = new("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);

    [AvaloniaFact]
    public void File_EqualSignInsteadOfItsButtons()
    {
        MarkDone(Notes);

        var row = Row("notes.md");
        Assert.Empty(ActionButtons(row));
        var mark = DoneMark(row)!;
        Assert.Equal("=", ((TextBlock)mark.Child!).Text);
        Assert.Equal("Copié vers la destination par l'exécution", ToolTip.GetTip(mark));
    }

    [AvaloniaFact]
    public void File_SameMarkAsAnEqualFile()
    {
        MarkDone(Notes);
        ShowEqualFiles();

        var done = (TextBlock)DoneMark(Row("notes.md"))!.Child!;
        var equal = Row("README.md").GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == "=");
        Assert.Equal((equal.FontSize, equal.Opacity, equal.FontWeight), (done.FontSize, done.Opacity, done.FontWeight));
    }

    [AvaloniaFact]
    public void File_NoTintAndNoStateIcon_LikeAnEqualFile()
    {
        // Before the run: tinted with its action's color, "≠" in the state column
        Assert.NotEqual(Avalonia.Media.Brushes.Transparent, ((Border)Row("notes.md").Child!).Background);
        Assert.Contains(RowGrid("notes.md").Children, c => Grid.GetColumn(c) == CompareRow.StateColumn);

        MarkDone(Notes);

        Assert.Equal(Avalonia.Media.Brushes.Transparent, ((Border)Row("notes.md").Child!).Background);
        Assert.DoesNotContain(RowGrid("notes.md").Children, c => Grid.GetColumn(c) == CompareRow.StateColumn);
    }

    // ------------------------------------------------------------------ Badges and counters

    private string Counter(string name) => _view.FindControl<TextBlock>(name)!.Text!;

    /// <summary>Text of a folder row's changes badge (null without one) and its tooltip.</summary>
    private (string? Count, string? Tip) Badge(string rowName) =>
        RowGrid(rowName).GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("changesBadge"))
            .Select(b => (((TextBlock)b.Child!).Text, ToolTip.GetTip(b) as string)).SingleOrDefault();

    [AvaloniaFact]
    public void Badge_FollowsTheRun_GoneOnceTheFolderIsEqual()
    {
        Assert.Equal("2", Badge("VibeClone/").Count);

        MarkDone(Notes);
        Assert.Equal(("1", "1 fichier différent · 1,2 Mo à transférer"), Badge("VibeClone/"));

        MarkDone(Mockup);
        Assert.Null(Badge("VibeClone/").Count);
    }

    [AvaloniaFact]
    public void Counters_FollowTheRun()
    {
        var toRight = int.Parse(Counter("lblPreviewToRight"));
        var toLeft = int.Parse(Counter("lblPreviewToLeft"));
        var delete = int.Parse(Counter("lblPreviewDelete"));
        var size = Counter("lblPreviewSize");

        // Bidirectional job: brouillon-v1.docx, only in the destination, is copied to the source
        MarkDone(Notes, Mockup, new FileTransfer("Ancien/brouillon-v1.docx", SyncAction.CopyToLeft));

        Assert.Equal((toRight - 2).ToString(), Counter("lblPreviewToRight"));
        Assert.Equal((toLeft - 1).ToString(), Counter("lblPreviewToLeft"));
        Assert.Equal(delete.ToString(), Counter("lblPreviewDelete"));
        Assert.NotEqual(size, Counter("lblPreviewSize"));
    }

    [AvaloniaFact]
    public void SelectedCard_FilesDoneLeaveIt()
    {
        var card = _view.FindControl<Border>("cardToRight")!;
        var center = CenterInWindow(card);
        _window.MouseDown(center, Avalonia.Input.MouseButton.Left);
        _window.MouseUp(center, Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(VisibleRows, r => r == Row("notes.md"));

        MarkDone(Notes, Mockup);

        Assert.DoesNotContain(VisibleRows, r => r.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text is "notes.md" or "maquette.png" or "VibeClone/"));
    }

    [AvaloniaFact]
    public void Folder_ASkippedFileLeft_ButtonsForItOnly()
    {
        // Notes/: réunions.md copied to the source, todo.txt (conflict) skipped: the folder still differs
        MarkDone(new FileTransfer("Notes/réunions.md", SyncAction.CopyToLeft));

        var folder = Row("Notes/");
        Assert.Null(DoneMark(folder));
        Assert.Equal("○", ActionButtons(folder).Single(b => b.FontWeight == Avalonia.Media.FontWeight.Bold).Content);
        Assert.NotNull(DoneMark(Row("réunions.md")));
    }

    [AvaloniaFact]
    public void OtherFiles_KeepTheirButtons()
    {
        MarkDone(Notes);

        Assert.Null(DoneMark(Row("maquette.png")));
        Assert.Equal(3, ActionButtons(Row("maquette.png")).Count);
    }

    [AvaloniaFact]
    public void Folder_EqualSignOnceAllItsChangedFilesAreDone()
    {
        MarkDone(Notes);
        Assert.Null(DoneMark(Row("VibeClone/")));

        MarkDone(Mockup);

        var mark = DoneMark(Row("VibeClone/"))!;
        Assert.Equal("=", ((TextBlock)mark.Child!).Text);
        Assert.Equal("2 fichiers du dossier traités par l'exécution", ToolTip.GetTip(mark));
        // Projets/ still has ancien-projet.zip to copy to the source (bidirectional)
        Assert.Null(DoneMark(Row("Projets/")));
    }

    [AvaloniaFact]
    public void Folder_PartlyDone_ButtonsForTheOtherFilesOnly()
    {
        MarkDone(Notes);

        // ← on the folder: only maquette.png, still to do, gets the action
        ActionButtons(Row("VibeClone/"))[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("←", ActionButtons(Row("maquette.png")).Single(b => b.FontWeight == Avalonia.Media.FontWeight.Bold).Content);
        Assert.NotNull(DoneMark(Row("notes.md")));
    }

    [AvaloniaFact]
    public void PathNotInTheComparison_Ignored()
    {
        MarkDone(new FileTransfer("Ailleurs/autre.txt", SyncAction.CopyToRight));

        Assert.DoesNotContain(VisibleRows, r => DoneMark(r) is not null);
    }

    [AvaloniaFact]
    public void Deletion_TipSaysDeleted()
    {
        MarkDone(new FileTransfer("Ancien/brouillon-v1.docx", SyncAction.DeleteRight));

        Assert.Equal("Supprimé de la destination par l'exécution", ToolTip.GetTip(DoneMark(Row("brouillon-v1.docx"))!));
    }

    // ------------------------------------------------------------------ Sides as the run left them

    /// <summary>The texts of a row's cell in that column.</summary>
    private List<TextBlock> CellTexts(string rowName, int column) =>
        RowGrid(rowName).Children.Where(c => Grid.GetColumn(c) == column)
            .SelectMany(c => c.GetLogicalDescendants().OfType<TextBlock>().Prepend(c as TextBlock)).OfType<TextBlock>().ToList();

    [AvaloniaFact]
    public void Copy_TheOtherSideShowsTheCopiedFile()
    {
        // maquette.png, only in the source: "—" in the destination before the run
        Assert.Contains(CellTexts("maquette.png", CompareRow.RightNameColumn), t => t.Text == "—");

        MarkDone(Mockup);

        Assert.Contains(CellTexts("maquette.png", CompareRow.RightNameColumn), t => t.Text == "maquette.png");
        Assert.Equal("1,2 Mo", Assert.Single(CellTexts("maquette.png", CompareRow.RightNameColumn + 1)).Text);
    }

    [AvaloniaFact]
    public void Copy_NewerDateNoLongerInBold()
    {
        // notes.md, newer in the source: its date in bold until the run copies it
        static bool Bold(TextBlock t) => t.FontWeight == Avalonia.Media.FontWeight.SemiBold;
        Assert.True(Bold(Assert.Single(CellTexts("notes.md", 2))));

        MarkDone(Notes);

        Assert.False(Bold(Assert.Single(CellTexts("notes.md", 2))));
    }

    [AvaloniaFact]
    public void Deletion_NameStruckThroughOnThatSide_NoSize()
    {
        MarkDone(new FileTransfer("Ancien/brouillon-v1.docx", SyncAction.DeleteRight));

        var name = CellTexts("brouillon-v1.docx", CompareRow.RightNameColumn).Single(t => t.Text == "brouillon-v1.docx");
        Assert.Equal(Avalonia.Media.TextDecorations.Strikethrough, name.TextDecorations);
        Assert.Equal("Supprimé de la destination par l'exécution",
            ToolTip.GetTip(RowGrid("brouillon-v1.docx").Children.Single(c => Grid.GetColumn(c) == CompareRow.RightNameColumn)));
        Assert.Empty(CellTexts("brouillon-v1.docx", CompareRow.RightNameColumn + 1));
    }

    [AvaloniaFact]
    public void Deletion_FolderStruckThroughOnceAllItsFilesAreDeleted()
    {
        static bool Struck(List<TextBlock> texts) => texts.Any(t => t.Text == "Ancien/" && t.TextDecorations == Avalonia.Media.TextDecorations.Strikethrough);

        MarkDone(new FileTransfer("Ancien/brouillon-v1.docx", SyncAction.DeleteRight));
        Assert.False(Struck(CellTexts("Ancien/", CompareRow.RightNameColumn)));

        MarkDone(new FileTransfer("Ancien/brouillon-v2.docx", SyncAction.DeleteRight));

        Assert.True(Struck(CellTexts("Ancien/", CompareRow.RightNameColumn)));
    }

    [AvaloniaFact]
    public void NewComparison_MarksGone()
    {
        MarkDone(Notes);

        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.Null(DoneMark(Row("notes.md")));
        Assert.Equal(3, ActionButtons(Row("notes.md")).Count);
    }
}
