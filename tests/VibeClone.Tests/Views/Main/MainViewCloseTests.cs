using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Dialogs;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView: closing the window while jobs run.</summary>
public sealed class MainViewCloseTests : MainViewTestBase
{
    private void StartWithARun()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));
    }

    private Task<bool> Ask()
    {
        var answer = _view.ConfirmStopRunsAsync();
        Dispatcher.UIThread.RunJobs();
        return answer;
    }

    private void Answer(string button)
    {
        var dialog = Assert.IsType<MessageDialog>(Assert.Single(_window.OwnedWindows));
        Click(dialog.FindControl<Button>(button)!);
    }

    [AvaloniaFact]
    public void HasRuns_OnlyWhileAJobRuns()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Assert.False(_view.HasRuns);

        Click(InDetail<Button>("btnRun"));
        Assert.True(_view.HasRuns);

        _rclone.Runs.Single().End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Assert.False(_view.HasRuns);
    }

    [AvaloniaFact]
    public async Task StopAndQuit_RunStopped_OutcomeInTheSavedHistory()
    {
        StartWithARun();
        var answer = Ask();
        Assert.Equal("Un job est en cours", DialogHeading());

        Answer("btnPrimary");

        Assert.True(await answer);
        Assert.False(_view.HasRuns);
        Assert.Equal(RunOutcomeKind.Cancelled, (await _rclone.Runs.Single().Outcome).Kind);
        var saved = new JobStore(_folder).LoadAll().Jobs.Single();
        Assert.Equal(RunResult.Interrupted, saved.RunState.History.Single().Result);
    }

    [AvaloniaFact]
    public async Task Continue_RunGoesOn()
    {
        StartWithARun();
        var answer = Ask();

        Answer("btnSecondary");

        Assert.False(await answer);
        Assert.True(_view.HasRuns);
        Assert.Equal(JobStatus.Running, ListedJobs[0].RunState.Status);
    }

    [AvaloniaFact]
    public async Task RunEndedWhileAsking_StopAndQuit_ClosesAnyway_RunCompleted()
    {
        StartWithARun();
        var answer = Ask();
        _rclone.Runs.Single().End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        Answer("btnPrimary");

        Assert.True(await answer);
        Assert.Equal(JobStatus.Success, ListedJobs[0].RunState.Status);
    }

    [AvaloniaFact]
    public void StopRuns_WithoutAsking()
    {
        StartWithARun();

        _view.StopRuns();
        Dispatcher.UIThread.RunJobs();

        Assert.False(_view.HasRuns);
        Assert.Empty(_window.OwnedWindows);
    }
}
