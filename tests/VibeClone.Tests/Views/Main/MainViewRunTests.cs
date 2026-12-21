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

/// <summary>MainView: running a job, its progress and log, stop and resume.</summary>
public sealed class MainViewRunTests : MainViewTestBase
{
    [AvaloniaFact]
    public void Run_RcloneReady_JobRunning()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Click(InDetail<Button>("btnRun"));

        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);
        Assert.Contains("1 en cours", Find<TextBlock>(JobList, "lblSummary").Text);
        Assert.Empty(_window.OwnedWindows);
    }

    [AvaloniaFact]
    public void Run_RcloneMissing_MessageAndNotStarted()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rcloneReady: false);

        Click(InDetail<Button>("btnRun"));

        Assert.NotEqual(JobStatus.Running, ListedJobs[0].RunState.Status);
        var dialog = Assert.IsType<MessageDialog>(Assert.Single(_window.OwnedWindows));
        Assert.Equal("rclone introuvable", dialog.FindControl<TextBlock>("lblHeading")!.Text);
    }

    private TextBox RunLog => Find<TextBox>(Find<JobRunsView>(JobDetail, "ctlRuns"), "txtLog");

    [AvaloniaFact]
    public void Run_EndingAtOnce_ItsReportsKeptInTheLog()
    {
        WriteJobs(("Photos", @"C:Photos"));
        Start(rclone: new FakeRclone
        {
            Immediate = progress =>
            {
                progress.Report(new RunProgress(new RunStats(0, 0, 0, TimeSpan.Zero), ["2026/12/10 10:00:00 NOTICE: There was nothing to transfer"]));
                return new RunOutcome(RunOutcomeKind.Completed);
            },
        });

        Click(InDetail<Button>("btnRun"));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(JobStatus.Success, ListedJobs[0].RunState.Status);
        Assert.Contains("NOTICE: There was nothing to transfer", ListedJobs[0].RunState.Log);
    }

    [AvaloniaFact]
    public void Run_LastReportsJustBeforeTheEnd_KeptInTheLog()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        var run = Assert.Single(_rclone.Runs);

        // rclone writes its last lines and ends at once: the reports are not handled yet when the run returns
        run.Report(1_000, 1_000, "2026/12/10 10:00:00 ERROR : b.jpg: permission denied");
        run.End(new RunOutcome(RunOutcomeKind.Failed, Message: "b.jpg: permission denied"));
        Dispatcher.UIThread.RunJobs();

        var log = ListedJobs[0].RunState.Log;
        Assert.Contains("ERROR : b.jpg: permission denied", log);
        // ... before the end of the run
        Assert.True(log.IndexOf("ERROR : b.jpg", StringComparison.Ordinal) < log.LastIndexOf("b.jpg: permission denied", StringComparison.Ordinal));
        Assert.Equal(JobStatus.Error, ListedJobs[0].RunState.Status);
    }

    [AvaloniaFact]
    public async Task Run_ProgressAndLogFollowRclone()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        var run = Assert.Single(_rclone.Runs);

        run.Report(250, 1_000, "2026/12/10 10:00:00 INFO  : a.jpg: Copied (new)");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(25, ListedJobs[0].RunState.Progress);
        Assert.Equal("25 %", InDetail<TextBlock>("lblProgressPercent").Text);
        Assert.Contains("1 transfert ·", InDetail<TextBlock>("lblProgressStats").Text);
        // The log box was refreshed just before (start of the run): the line comes at the end of the wait
        await Task.Delay(JobRunsView.LogRefreshInterval * 2, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Assert.EndsWith("a.jpg: Copied (new)\n", RunLog.Text);
        Assert.Equal(@"C:\Photos", run.Job.Source);
    }

    [AvaloniaFact]
    public void Run_Completed_SuccessInHistory_Saved()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));

        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        var job = ListedJobs[0];
        Assert.Equal(JobStatus.Success, job.RunState.Status);
        Assert.Equal(RunResult.Success, job.RunState.History.Single().Result);
        Assert.False(InDetail<Button>("btnStop").IsVisible);
        Assert.Equal(JobStatus.Success, new JobStore(_folder).LoadAll().Jobs.Single().RunState.Status);
        Assert.Equal(job.RunState.History, new JobStore(_folder).LoadAll().Jobs.Single().RunState.History);
    }

    [AvaloniaFact]
    public void Stop_RunCancelled_InterruptedInHistory()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[0].Report(400, 1_000);
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnStop"));

        var job = ListedJobs[0];
        Assert.Equal(RunOutcomeKind.Cancelled, _rclone.Runs[0].Outcome.Result.Kind);
        Assert.Equal(JobStatus.Warning, job.RunState.Status);
        Assert.Equal(RunResult.Interrupted, job.RunState.History.Single().Result);
        Assert.Equal(40, job.RunState.History.Single().Percent);
    }

    [AvaloniaFact]
    public void Stop_SomeFilesDone_ButtonSaysReprendre()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Assert.Equal("▶  Lancer", RunLabel());
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        var job = ListedJobs[0];
        Assert.Equal(JobStatus.Warning, job.RunState.Status);
        Assert.Equal(RunResult.Interrupted, job.RunState.History.Single().Result);
        Assert.Equal(1, job.RunState.History.Single().Files);
        Assert.Equal("▶  Reprendre", RunLabel());
        Assert.NotNull(ToolTip.GetTip(InDetail<Button>("btnRun")));
    }

    [AvaloniaFact]
    public void Stop_NothingDoneYet_ButtonSaysLancer()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));

        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("▶  Lancer", RunLabel());
        Assert.False(InDetail<Border>("pnlProgress").IsVisible);
    }

    /// <summary>Starts a run, has it process a file and 40 % of the bytes (400 Mo of 1 Go), then stops it.</summary>
    private void RunAndStopAt40Percent()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        _rclone.Runs[0].Report(400_000_000, 1_000_000_000);
        Dispatcher.UIThread.RunJobs();
        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Stop_SomeFilesDone_ProgressBarStaysWhereItStopped()
    {
        RunAndStopAt40Percent();

        Assert.True(InDetail<Border>("pnlProgress").IsVisible);
        Assert.Equal(40, InDetail<ProgressBar>("prgJob").Value);
        Assert.Equal("40 %", InDetail<TextBlock>("lblProgressPercent").Text);
        Assert.Contains("Copie arrêtée : ", InDetail<TextBlock>("lblProgressTitle").Text);
        Assert.Equal("400,0 Mo / 1,0 Go", InDetail<TextBlock>("lblProgressStats").Text);
    }

    [AvaloniaFact]
    public void ProgressTitle_LongPaths_CutWithAnEllipsis_FullTitleInTooltip()
    {
        RunAndStopAt40Percent();

        var title = InDetail<TextBlock>("lblProgressTitle");
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, title.TextTrimming);
        Assert.Equal(title.Text, ToolTip.GetTip(title));
    }

    [AvaloniaFact]
    public void Resume_ProgressGoesOnFromWhereItStopped()
    {
        RunAndStopAt40Percent();

        Click(InDetail<Button>("btnRun"));
        Dispatcher.UIThread.RunJobs();
        // Before rclone reports anything: still 40 %
        Assert.Equal("40 %", InDetail<TextBlock>("lblProgressPercent").Text);
        Assert.Contains(" en cours : ", InDetail<TextBlock>("lblProgressTitle").Text);

        // The files left: 300 Mo done of 600 Mo, after the 400 Mo of the first run
        _rclone.Runs[1].Report(300_000_000, 600_000_000);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("70 %", InDetail<TextBlock>("lblProgressPercent").Text);
        Assert.StartsWith("700,0 Mo / 1,0 Go", InDetail<TextBlock>("lblProgressStats").Text);
    }

    [AvaloniaFact]
    public void Resume_Completed_ButtonSaysLancerAgain()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[1].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("▶  Lancer", RunLabel());
        Assert.Null(ToolTip.GetTip(InDetail<Button>("btnRun")));
        Assert.False(InDetail<Border>("pnlProgress").IsVisible);
    }

    [AvaloniaFact]
    public void RunButton_KeepsItsWidth_BothLabelsFit()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        var button = InDetail<Button>("btnRun");
        Dispatcher.UIThread.RunJobs();
        var width = button.Bounds.Width;
        Assert.True(InDetail<TextBlock>("lblResume").Bounds.Width <= width - button.Padding.Left - button.Padding.Right,
            "« Reprendre » must fit in the button while « Lancer » is shown");

        Click(button);
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("▶  Reprendre", RunLabel());
        Assert.Equal(width, button.Bounds.Width);
    }

    /// <summary>The run button's label the user sees: both are laid out, the hidden one is transparent.</summary>
    private string RunLabel() =>
        new[] { InDetail<TextBlock>("lblRun"), InDetail<TextBlock>("lblResume") }.Single(t => t.Opacity > 0).Text!;

    [AvaloniaFact]
    public void Delete_RunningJob_RunStopped()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));

        ClickMenu("mnuDelete");

        Assert.True(_rclone.Runs[0].Outcome.IsCompleted);
        Assert.Empty(ListedJobs);
    }

    [AvaloniaFact]
    public void RunAll_EveryJobRunsAtOnce()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();

        Click(Find<Button>(JobList, "btnRunAll"));

        Assert.Equal([@"C:\Photos", @"C:\Docs"], _rclone.Runs.Select(r => r.Job.Source));
        Assert.Contains("2 en cours", Find<TextBlock>(JobList, "lblSummary").Text);
    }

    [AvaloniaFact]
    public void Run_RcloneCannotRunYet_MessageAndNotStarted()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rclone: new FakeRclone { CanRun = false });

        Click(InDetail<Button>("btnRun"));

        Assert.Empty(_rclone.Runs);
        Assert.Equal(JobStatus.Never, ListedJobs[0].RunState.Status);
        Assert.Equal("Exécution pas encore disponible", DialogHeading());
    }

    [AvaloniaFact]
    public void RunAll_RcloneCannotRunYet_OneMessageOnly()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start(rclone: new FakeRclone { CanRun = false });

        Click(Find<Button>(JobList, "btnRunAll"));

        Assert.Equal("Exécution pas encore disponible", DialogHeading());
        Assert.Empty(_rclone.Runs);
    }
}
