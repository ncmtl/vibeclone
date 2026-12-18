using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: the plan a run follows (the actions chosen), and the read-only mode while it runs.</summary>
public class CompareViewPlanTests : CompareViewTestBase
{
    protected override SyncMode Mode => SyncMode.Sync;

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks one of the ← ○ → buttons of a row (0, 1, 2).</summary>
    private void ChooseAction(string rowName, int button) => Click(ActionButtons(Row(rowName))[button]);

    private static List<FileTransfer> ByPath(IEnumerable<FileTransfer> plan) => plan.OrderBy(t => t.Path, StringComparer.Ordinal).ToList();

    [AvaloniaFact]
    public void Plan_DefaultActions_SameAsRclonesOwnPlan()
    {
        var plan = _view.Plan()!;

        Assert.Equal(ByPath(SyncActions.Plan(RcloneMockData.Small(DateTime.Now), Mode)), ByPath(plan));
    }

    [AvaloniaFact]
    public void Plan_ChosenActions()
    {
        // notes.md: ← instead of → ; ancien-projet.zip (destination only): ○, ignored
        ChooseAction("notes.md", 0);
        ChooseAction("ancien-projet.zip", 1);

        var plan = _view.Plan()!;

        Assert.Contains(new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToLeft), plan);
        Assert.DoesNotContain(plan, t => t.Path == "Projets/ancien-projet.zip");
    }

    [AvaloniaFact]
    public void Plan_InTheOrderOfTheGrid_DeletionsNotMovedToTheEnd()
    {
        // maquette.png only in the source: ← deletes it there; it stays before notes.md, as in the grid
        ChooseAction("maquette.png", 0);

        var plan = _view.Plan()!.Select(t => t.Path).ToList();

        Assert.True(plan.IndexOf("Projets/VibeClone/maquette.png") < plan.IndexOf("Projets/VibeClone/notes.md"));
        Assert.NotEqual("Projets/VibeClone/maquette.png", plan[^1]);
    }

    [AvaloniaFact]
    public void Plan_FilesAlreadyDoneLeftOut()
    {
        _view.MarkDone([new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToRight)]);

        Assert.DoesNotContain(_view.Plan()!, t => t.Path == "Projets/VibeClone/notes.md");
    }

    [AvaloniaFact]
    public void Plan_NoComparison_Null()
    {
        _view.Clear();

        Assert.Null(_view.Plan());
    }

    [AvaloniaFact]
    public void Plan_ComparisonWithoutChanges_Empty()
    {
        _view.Show(new JobDefinition { Mode = SyncMode.Sync }, [new CompareItem("a.txt", CompareState.Equal, 1, DateTime.Now, 1, DateTime.Now)]);

        Assert.Empty(_view.Plan()!);
    }

    [AvaloniaFact]
    public void ReadOnly_OnlyTheChosenActionShown_EvenOnHover_NothingClickable()
    {
        _view.SetReadOnly(true);
        Dispatcher.UIThread.RunJobs();
        var row = Row("notes.md");

        MoveMouseTo(row);

        Assert.Equal([0, 0, 1], ActionButtons(row).Select(b => b.Opacity));
        Assert.All(ActionButtons(row), b => Assert.False(b.IsHitTestVisible));
        Assert.False(_view.FindControl<Button>("btnResetActions")!.IsEnabled);
    }

    [AvaloniaFact]
    public void ReadOnly_RowsBuiltLaterToo()
    {
        _view.SetReadOnly(true);
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.All(ActionButtons(Row("notes.md")), b => Assert.False(b.IsHitTestVisible));
    }

    [AvaloniaFact]
    public void ReadOnly_Ended_ActionsCanChangeAgain()
    {
        _view.SetReadOnly(true);
        _view.SetReadOnly(false);
        Dispatcher.UIThread.RunJobs();

        ChooseAction("notes.md", 0);

        Assert.Equal(FontWeight.Bold, ActionButtons(Row("notes.md"))[0].FontWeight);
        Assert.True(_view.FindControl<Button>("btnResetActions")!.IsEnabled);
    }

    // ------------------------------------------------------------------ Bidirectional: read-only

    [AvaloniaFact]
    public void Bisync_ReadOnly_NoteShown_NothingClickable_NoPlan_EvenAfterARun()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        AssertReadOnlyBisync();

        _view.SetReadOnly(true);
        _view.SetReadOnly(false);
        Dispatcher.UIThread.RunJobs();

        AssertReadOnlyBisync();
    }

    private void AssertReadOnlyBisync()
    {
        Assert.Equal(CompareFormat.BisyncFirstRunNote, _view.FindControl<TextBlock>("lblReadOnlyNote")!.Text);
        MoveMouseTo(Row("notes.md"));
        Assert.True(_view.FindControl<Border>("pnlReadOnlyNote")!.IsVisible);
        Assert.False(_view.FindControl<Button>("btnResetActions")!.IsEnabled);
        Assert.All(ActionButtons(Row("notes.md")), b => Assert.False(b.IsHitTestVisible));
        Assert.Null(_view.Plan());
    }

    [AvaloniaFact]
    public void Bisync_ThenAnotherMode_NoteHidden_ActionsCanChange()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Sync }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.False(_view.FindControl<Border>("pnlReadOnlyNote")!.IsVisible);
        Assert.True(_view.FindControl<Button>("btnResetActions")!.IsEnabled);
        Assert.NotNull(_view.Plan());
    }

    [AvaloniaFact]
    public void Clear_NoteHidden()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync }, RcloneMockData.Small(DateTime.Now));

        _view.Clear();

        Assert.False(_view.FindControl<Border>("pnlReadOnlyNote")!.IsVisible);
    }

    [AvaloniaFact]
    public void Bisync_ItsListingsThere_NoteSaysWhatChangedSinceItsLastRun()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync },
            [new CompareItem("a.txt", CompareState.Equal, 1, DateTime.Now, 1, DateTime.Now) { Changed = ChangedSides.None }]);

        Assert.Equal(CompareFormat.BisyncNote, _view.FindControl<TextBlock>("lblReadOnlyNote")!.Text);
    }
}
