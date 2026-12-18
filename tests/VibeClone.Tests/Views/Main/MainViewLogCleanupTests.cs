using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Logs;
using VibeClone.Services.Settings;

namespace VibeClone.Tests.Views.Main;

/// <summary>Old log files: only the most recent ones of the job stay once a run ends (Paramètres: "Garder les N derniers journaux").</summary>
public class MainViewLogCleanupTests : MainViewTestBase
{
    private string JobLogsFolder => RunLogFile.JobFolder(Path.Combine(_folder, "logs"), ListedJobs[0].Definition.Id);

    /// <summary>Old log files of the first job, written before the run: "old-1.log" (oldest) to "old-n.log".</summary>
    private void WriteOldLogs(int count)
    {
        Directory.CreateDirectory(JobLogsFolder);
        for (var i = 1; i <= count; i++)
        {
            var path = Path.Combine(JobLogsFolder, $"old-{i}.log");
            File.WriteAllText(path, "ancien");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-10 + i));
        }
    }

    private void SaveSettings(int logsToKeep) => new SettingsStore(_folder).Save(new AppSettings { LogsToKeep = logsToKeep });

    private string RunToTheEnd()
    {
        Click(InDetail<Button>("btnRun"));
        _rclone.Runs[^1].End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        return ListedJobs[0].RunState.History[0].LogFile!;
    }

    private List<string> LogFiles() => Directory.GetFiles(JobLogsFolder).Select(Path.GetFileName).Order().ToList()!;

    [AvaloniaFact]
    public void RunEnds_OnlyTheLatestLogsKept_ItsOwnIncluded()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Directory.CreateDirectory(_folder);
        SaveSettings(3);
        Start();
        WriteOldLogs(4);

        var current = RunToTheEnd();

        Assert.Equal(new[] { "old-3.log", "old-4.log", Path.GetFileName(current) }.Order(), LogFiles());
    }

    [AvaloniaFact]
    public void ZeroKept_AllLogsKept()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        SaveSettings(0);
        Start();
        WriteOldLogs(4);

        RunToTheEnd();

        Assert.Equal(5, LogFiles().Count);
    }

    [AvaloniaFact]
    public void Default_HundredKept()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        WriteOldLogs(AppSettings.DefaultLogsToKeep);

        RunToTheEnd();

        Assert.Equal(AppSettings.DefaultLogsToKeep, LogFiles().Count);
        Assert.DoesNotContain("old-1.log", LogFiles());
    }
}
