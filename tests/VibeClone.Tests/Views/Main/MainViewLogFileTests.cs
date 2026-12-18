using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Logs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main;

/// <summary>"Exécutions" tab: opening the log file of a run and the folder of the job's logs.</summary>
public class MainViewLogFileTests : MainViewTestBase
{
    private JobRunsView Runs => Find<JobRunsView>(JobDetail, "ctlRuns");

    private Button OpenLogFile => Find<Button>(Runs, "btnOpenLogFile");

    private Button OpenLogsFolder => Find<Button>(Runs, "btnOpenLogsFolder");

    private string JobLogsFolder => RunLogFile.JobFolder(Path.Combine(_folder, "logs"), ListedJobs[0].Definition.Id);

    /// <summary>Runs the job to its end; returns the path of its log file.</summary>
    private string RunToTheEnd()
    {
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[^1].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        return ListedJobs[0].RunState.History[0].LogFile!;
    }

    [AvaloniaFact]
    public void NoRunYet_OpenFileDisabled()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Assert.False(OpenLogFile.IsEnabled);
    }

    [AvaloniaFact]
    public void DuringARun_OpensItsLogFile()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        Click(InDetail<Button>("btnRun"));

        Assert.True(OpenLogFile.IsEnabled);
        Click(OpenLogFile);

        var path = Assert.Single(_launcher.Opened);
        Assert.Equal(JobLogsFolder, Path.GetDirectoryName(path));
        Assert.True(File.Exists(path));
    }

    [AvaloniaFact]
    public void AfterTheRun_ItsLogFileKeptInTheHistory_EvenAfterARestart()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        var path = RunToTheEnd();

        Restart();
        Click(OpenLogFile);

        Assert.Equal([path], _launcher.Opened);
    }

    [AvaloniaFact]
    public void LogFileDeleted_MessageInsteadOfOpening()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        File.Delete(RunToTheEnd());

        Click(OpenLogFile);

        Assert.Empty(_launcher.Opened);
        Assert.Equal("Fichier journal introuvable", DialogHeading());
    }

    [AvaloniaFact]
    public void CannotBeOpened_MessageWithTheReason()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        RunToTheEnd();
        _launcher.Error = "Aucune application associée.";

        Click(OpenLogFile);

        Assert.Equal("Ouverture impossible", DialogHeading());
    }

    [AvaloniaFact]
    public void LogsFolder_OpensTheJobsFolder()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        RunToTheEnd();

        Click(OpenLogsFolder);

        Assert.Equal([JobLogsFolder], _launcher.Opened);
    }

    [AvaloniaFact]
    public void LogsFolder_NoRunYet_Message()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Click(OpenLogsFolder);

        Assert.Empty(_launcher.Opened);
        Assert.Equal("Aucun fichier journal", DialogHeading());
    }
}
