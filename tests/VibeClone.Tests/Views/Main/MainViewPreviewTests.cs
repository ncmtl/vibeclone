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

/// <summary>MainView: the preview of a job, kept across stops, runs and job changes, cleared when the job changes.</summary>
public sealed class MainViewPreviewTests : MainViewPreviewTestBase
{
    [AvaloniaFact]
    public void Preview_ComparisonFromRclone_ShownInTheAperçuTab()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Click(InDetail<Button>("btnPreview"));

        Assert.Equal(@"C:\Photos", Assert.Single(_rclone.Compared).Source);
        Assert.Same(InDetail<TabItem>("tabPreview"), InDetail<TabControl>("tabDetail").SelectedItem);
        Assert.NotEmpty(Find<Panel>(Find<CompareView>(JobDetail, "ctlCompare"), "pnlCompare").Children);
    }

    [AvaloniaFact]
    public void Preview_KeptWhenTheRunIsStopped()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        var rows = CompareRows.Children.Count;
        Click(InDetail<Button>("btnRun"));

        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(JobStatus.Warning, ListedJobs[0].RunState.Status);
        Assert.Equal(rows, CompareRows.Children.Count);
        // The "Exécutions" tab shows the run in its history
        Assert.Single(Find<ListBox>(Find<JobRunsView>(JobDetail, "ctlRuns"), "lstHistory").Items);
    }

    [AvaloniaFact]
    public void Preview_KeptWhenTheRunEnds()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        var rows = CompareRows.Children.Count;
        Click(InDetail<Button>("btnRun"));

        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(rows, CompareRows.Children.Count);
        Assert.False(InDetail<Button>("btnStop").IsVisible);
    }

    [AvaloniaFact]
    public void Preview_FilesProcessedByTheRunChecked_AndStillAfterIt()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        Click(InDetail<Button>("btnRun"));

        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToRight));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, DoneRows());

        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, DoneRows());
    }

    [AvaloniaFact]
    public void Preview_OfAnotherJob_NotMarkedByARun()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        Click(InDetail<Button>("btnRun"));
        Select(ListedJobs[1]);
        Click(InDetail<Button>("btnPreview"));

        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToRight));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, DoneRows());
    }

    [AvaloniaFact]
    public void Preview_AnotherJobDisplayedThenBack_KeptWithItsActions()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var photos = ListedJobs[0];
        Click(InDetail<Button>("btnPreview"));
        var rows = CompareRows.Children.Count;
        Click(PreviewButtons("notes.md")[0]); // ← instead of →

        Select(ListedJobs[1]);
        Assert.Empty(CompareRows.Children);
        Select(photos);

        Assert.Equal(rows, CompareRows.Children.Count);
        Click(InDetail<Button>("btnRun"));
        Assert.Single(_rclone.Compared);
        Assert.Contains(new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToLeft), _rclone.Runs[0].Plan!);
    }

    [AvaloniaFact]
    public void Stopped_AnotherJobDisplayedThenBack_StillReprendre_FilesLeft()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var photos = ListedJobs[0];
        Click(InDetail<Button>("btnRun"));
        var done = new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);
        _rclone.Runs[0].Transfer(done);
        Click(InDetail<Button>("btnStop"));
        Dispatcher.UIThread.RunJobs();

        Select(ListedJobs[1]);
        Assert.Equal(0, InDetail<TextBlock>("lblResume").Opacity);
        Select(photos);

        Assert.Equal(1, InDetail<TextBlock>("lblResume").Opacity);
        Assert.Equal(1, DoneRows());
        Click(InDetail<Button>("btnRun"));
        Assert.Single(_rclone.Compared);
        Assert.Equal(_rclone.Runs[0].Plan!.Except([done]).OrderBy(f => f.Path), _rclone.Runs[1].Plan!.OrderBy(f => f.Path));
    }

    [AvaloniaFact]
    public void Run_WhileAnotherJobDisplayed_FilesMarkedInItsPreview_ResumedFromThere()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var photos = ListedJobs[0];
        Click(InDetail<Button>("btnRun"));
        Select(ListedJobs[1]);

        var done = new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);
        _rclone.Runs[0].Transfer(done);
        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Cancelled));
        Dispatcher.UIThread.RunJobs();
        Select(photos);

        Assert.Equal(1, DoneRows());
        Assert.Equal(1, InDetail<TextBlock>("lblResume").Opacity);
        Click(InDetail<Button>("btnRun"));
        Assert.DoesNotContain(done, _rclone.Runs[1].Plan!);
    }

    [AvaloniaFact]
    public void Completed_WhileAnotherJobDisplayed_NextRunComparesAgain()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var photos = ListedJobs[0];
        Click(InDetail<Button>("btnRun"));
        Select(ListedJobs[1]);
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/maquette.png", SyncAction.CopyToRight));
        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Select(photos);

        Assert.Equal(0, InDetail<TextBlock>("lblResume").Opacity);
        Click(InDetail<Button>("btnRun"));
        Assert.Equal(2, _rclone.Compared.Count);
    }

    [AvaloniaFact]
    public void Running_AnotherJobDisplayedThenBack_PreviewReadOnlyAndFollowsTheRun()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var photos = ListedJobs[0];
        Click(InDetail<Button>("btnRun"));
        Select(ListedJobs[1]);
        Select(photos);

        Assert.All(PreviewButtons("notes.md"), b => Assert.False(b.IsHitTestVisible));
        _rclone.Runs[0].Transfer(new FileTransfer("Projets/VibeClone/notes.md", SyncAction.CopyToRight));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, DoneRows());

        // Ended while another job is displayed: editable again when back
        Select(ListedJobs[1]);
        _rclone.Runs[0].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        Select(photos);
        Assert.Contains(PreviewButtons("maquette.png"), b => b.IsHitTestVisible);
    }

    [AvaloniaFact]
    public void Preview_ClearedWhenTheSourceChanges_RunComparesTheNewSource()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));
        // Back to the form (the preview selected the Aperçu tab)
        InDetail<TabControl>("tabDetail").SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        TypeInDetail("txtSource", @"E:\Photos");
        Assert.Empty(CompareRows.Children);

        Click(InDetail<Button>("btnRun"));
        Assert.Equal(@"E:\Photos", _rclone.Compared[1].Source);
        Assert.NotNull(_rclone.Runs[0].Plan);
    }

    [AvaloniaFact]
    public void Preview_KeptWhenTheNameChanges()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnPreview"));

        TypeInDetail("txtJobName", "Mes photos");

        Assert.NotEmpty(CompareRows.Children);
    }

    [AvaloniaFact]
    public void Preview_Bisync_AsksWithItsWorkingFolderInTheDataFolder_ReadOnly()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        InDetail<RadioButton>("rdoBisync").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Click(InDetail<Button>("btnPreview"));

        var def = ListedJobs[0].Definition;
        Assert.Equal(JobStore.BisyncWorkDir(_folder, def.Id, def.Source, def.Destination), Assert.Single(_rclone.Compared).BisyncWorkDir);
        var compare = Find<CompareView>(JobDetail, "ctlCompare");
        Assert.True(Find<Border>(compare, "pnlReadOnlyNote").IsVisible);
        Assert.False(Find<Button>(compare, "btnResetActions").IsEnabled);
    }
}
