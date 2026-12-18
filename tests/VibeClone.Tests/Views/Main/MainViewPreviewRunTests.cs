using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Services.Settings;
using VibeClone.Views.Dialogs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.JobDetail;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView: files fixed before the run: compared first or not, and the run follows the preview.</summary>
public sealed class MainViewPreviewRunTests : MainViewPreviewTestBase
{
    /// <summary>The run follows the default actions of the comparison (in any order: the preview gives the grid's).</summary>
    private void AssertDefaultPlan(FakeRun run) =>
        Assert.Equal(
            SyncActions.Plan(_rclone.Items, run.Job.Mode).OrderBy(t => t.Path, StringComparer.Ordinal),
            run.Plan!.OrderBy(t => t.Path, StringComparer.Ordinal));

    [AvaloniaFact]
    public void Run_WithoutPreview_ComparedFirst_PreviewFilled_RunFollowsIt()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Click(InDetail<Button>("btnRun"));

        Assert.Equal(@"C:\Photos", Assert.Single(_rclone.Compared).Source);
        Assert.Same(InDetail<TabItem>("tabPreview"), InDetail<TabControl>("tabDetail").SelectedItem);
        Assert.NotEmpty(CompareRows.Children);
        AssertDefaultPlan(_rclone.Runs[0]);
        // The comparison is made during the run: its actions cannot be changed
        Assert.All(PreviewButtons("notes.md"), b => Assert.False(b.IsHitTestVisible));
    }

    [AvaloniaFact]
    public void Run_RcloneCannotCompare_NoComparison_RcloneDecides()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rclone: new FakeRclone { CanCompare = false });

        Click(InDetail<Button>("btnRun"));

        Assert.Empty(_rclone.Compared);
        Assert.Null(_rclone.Runs[0].Plan);
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);
    }

    [AvaloniaFact]
    public void Run_AfterPreview_NotComparedAgain()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));

        Click(InDetail<Button>("btnRun"));

        Assert.Single(_rclone.Compared);
        Assert.NotNull(_rclone.Runs[0].Plan);
    }

    [AvaloniaTheory]
    [InlineData(RunOutcomeKind.Cancelled)]
    [InlineData(RunOutcomeKind.Failed)]
    public void Resume_AfterARunStoppedOrFailed_NotComparedAgain_OnlyTheFilesLeft(RunOutcomeKind ended)
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        var done = new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);
        _rclone.Runs[0].Transfer(done);
        _rclone.Runs[0].End(new RunOutcome(ended));
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnRun"));

        Assert.Single(_rclone.Compared);
        var left = _rclone.Runs[1].Plan!;
        Assert.DoesNotContain(done, left);
        Assert.Equal(_rclone.Runs[0].Plan!.Except([done]).OrderBy(f => f.Path), left.OrderBy(f => f.Path));
    }

    [AvaloniaFact]
    public void RunAgain_AfterARunCompleted_ComparedAgain()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnRun"));

        Assert.Equal(2, _rclone.Compared.Count);
        // The new comparison's plan, not what was left of the first one
        AssertDefaultPlan(_rclone.Runs[1]);
    }

    [AvaloniaFact]
    public void RunAgain_StoppedBeforeAnyFile_PreviewPlanAgain_NotComparedAgain()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnRun"));

        Assert.Single(_rclone.Compared);
        AssertDefaultPlan(_rclone.Runs[1]);
    }

    [AvaloniaFact]
    public void Run_JobNotShown_ComparedWithTheDefaultActions()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        Click(Find<Button>(Find<JobListView>(_view, "ctlJobList"), "btnRunAll"));

        Assert.Equal(2, _rclone.Compared.Count);
        Assert.All(_rclone.Runs, run => AssertDefaultPlan(run));
    }

    [AvaloniaFact]
    public void StoppedWhileComparing_Cancelled_NotRun()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        _rclone.CompareHold = new TaskCompletionSource();
        Click(InDetail<Button>("btnRun"));
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);

        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(_rclone.Runs);
        Assert.Equal(JobStatus.Warning, ListedJobs[0].RunState.Status);
    }

    [AvaloniaFact]
    public void Run_AfterPreview_FollowsTheActionsChosenThere()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        // notes.md (newer in the source): ○ instead of →
        Click(PreviewButtons("notes.md")[1]);

        Click(InDetail<Button>("btnRun"));

        var plan = _rclone.Runs[0].Plan!;
        Assert.DoesNotContain(plan, t => t.Path == "Projets/VibeClone/notes.md");
        Assert.Contains(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight), plan);
    }

    [AvaloniaFact]
    public void Run_PreviewReadOnlyWhileItRuns()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));

        Click(InDetail<Button>("btnRun"));
        Assert.All(PreviewButtons("notes.md"), b => Assert.False(b.IsHitTestVisible));

        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(PreviewButtons("notes.md"), b => b.IsHitTestVisible);
    }

    [AvaloniaFact]
    public void Preview_OtherJobShownDuringARun_NotReadOnly()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        Click(InDetail<Button>("btnRun"));

        Select(ListedJobs[1]);
        Click(InDetail<Button>("btnPreview"));

        Assert.Contains(PreviewButtons("notes.md"), b => b.IsHitTestVisible);
    }

    // ------------------------------------------------------------------ Bidirectional: rclone bisync decides

    private void PreviewBisync()
    {
        InDetail<RadioButton>("rdoBisync").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Click(InDetail<Button>("btnPreview"));
    }

    [AvaloniaFact]
    public void Bisync_RunCompleted_TheChangesThePreviewShowedMarkedDone()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        PreviewBisync();

        Click(InDetail<Button>("btnRun"));
        Assert.Null(_rclone.Runs[0].Plan);
        Assert.Equal(0, DoneRows());
        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        Assert.True(DoneRows() > 0);
        Assert.All(PreviewButtons("notes.md"), b => Assert.False(b.IsHitTestVisible));
    }

    [AvaloniaFact]
    public void Bisync_RunCompleted_JobNotDisplayed_MarkedDoneToo()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        PreviewBisync();
        Click(InDetail<Button>("btnRun"));
        Select(ListedJobs[1]);

        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Select(ListedJobs[0]);

        Assert.True(DoneRows() > 0);
    }

    [AvaloniaTheory]
    [InlineData(RunOutcomeKind.Cancelled)]
    [InlineData(RunOutcomeKind.Failed)]
    public void Bisync_RunStoppedOrFailed_NothingMarkedDone(RunOutcomeKind ended)
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        PreviewBisync();
        Click(InDetail<Button>("btnRun"));

        _rclone.Runs[0].End(new RunOutcome(ended));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, DoneRows());
    }
}
