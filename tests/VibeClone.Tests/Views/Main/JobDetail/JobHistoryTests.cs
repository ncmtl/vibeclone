using VibeClone.Tests.Localization;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

public class JobHistoryTests
{
    private static readonly DateTime When = new(2026, 12, 7, 9, 30, 15);

    [Fact]
    public void Cells_DateOutcomeDurationFilesSizeDetail()
    {
        var run = new JobRunRecord
        {
            Ended = When, Duration = TimeSpan.FromSeconds(125), Result = RunResult.Success, Files = 12, Bytes = 3_400_000,
            Percent = 100, ExitCode = 0,
        };

        Assert.Equal(["07/12 09:30", "Succès", "2 min", "12 fichiers", "3,4 Mo", "terminé"], JobHistory.Cells(run));
    }

    [Fact]
    public void Cells_UnknownDurationFilesAndSize_Dash()
    {
        // History read from an older runs.json: files and size were not kept.
        var run = new JobRunRecord { Ended = new DateTime(2026, 1, 2, 3, 4, 0), Result = RunResult.Interrupted, Percent = 40 };

        Assert.Equal(["02/01 03:04", "Interrompu", "—", "—", "—", "40 % effectué"], JobHistory.Cells(run));
    }

    [Fact]
    public void Cells_InEnglish_MonthName()
    {
        using var _ = TestLanguage.Use("en");
        var run = new JobRunRecord { Ended = When, Result = RunResult.Success };

        Assert.Equal("Dec 7 09:30", JobHistory.Cells(run)[0]);
    }

    [Theory]
    [InlineData(RunResult.Success, "Succès")]
    [InlineData(RunResult.Warning, "Avertissement")]
    [InlineData(RunResult.Interrupted, "Interrompu")]
    [InlineData(RunResult.Error, "Erreur")]
    public void Outcome_FrenchName(RunResult result, string expected)
    {
        Assert.Equal(expected, JobHistory.Outcome(result));
    }

    [Fact]
    public void Detail_Warning_NumberOfErrors()
    {
        Assert.Equal("terminé avec 1 erreur", JobHistory.Detail(new JobRunRecord { Result = RunResult.Warning, Errors = 1 }));
        Assert.Equal("terminé avec 3 erreurs", JobHistory.Detail(new JobRunRecord { Result = RunResult.Warning, Errors = 3 }));
    }

    [Fact]
    public void Detail_Interrupted_PercentRounded()
    {
        Assert.Equal("42 % effectué", JobHistory.Detail(new JobRunRecord { Result = RunResult.Interrupted, Percent = 42.4 }));
    }

    [Fact]
    public void Detail_Error_MessageAndExitCode()
    {
        Assert.Equal("directory not found (code 3)",
            JobHistory.Detail(new JobRunRecord { Result = RunResult.Error, Message = "directory not found", ExitCode = 3 }));
    }

    [Fact]
    public void Detail_ErrorWithoutMessageOrCode_Echec()
    {
        Assert.Equal("échec", JobHistory.Detail(new JobRunRecord { Result = RunResult.Error }));
    }

    [Fact]
    public void Detail_ExitCodeZero_NotShown()
    {
        Assert.Equal("terminé", JobHistory.Detail(new JobRunRecord { Result = RunResult.Success, ExitCode = 0 }));
    }

    [Theory]
    [InlineData(0, "0 fichier")]
    [InlineData(1, "1 fichier")]
    [InlineData(2, "2 fichiers")]
    public void Files_SingularPlural(int count, string expected)
    {
        Assert.Equal(expected, JobHistory.Files(count));
    }

    [Theory]
    [InlineData(0, "0 erreur")]
    [InlineData(1, "1 erreur")]
    [InlineData(5, "5 erreurs")]
    public void Errors_SingularPlural(int count, string expected)
    {
        Assert.Equal(expected, JobHistory.Errors(count));
    }

    [Theory]
    [InlineData(RunResult.Success, JobStatus.Success)]
    [InlineData(RunResult.Error, JobStatus.Error)]
    [InlineData(RunResult.Interrupted, JobStatus.Warning)]
    [InlineData(RunResult.Warning, JobStatus.Warning)]
    public void OutcomeStatus_ColorOfTheOutcome(RunResult result, JobStatus expected)
    {
        Assert.Equal(expected, JobHistory.OutcomeStatus(result));
    }

    [Theory]
    [InlineData(0, "0 s")]
    [InlineData(8.4, "8 s")]
    [InlineData(59.4, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(150, "2 min")]
    [InlineData(3599, "59 min")]
    [InlineData(3600, "1 h 00")]
    [InlineData(3900, "1 h 05")]
    public void Duration_SecondsMinutesHours(double seconds, string expected)
    {
        Assert.Equal(expected, JobHistory.Duration(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void LogFile_NotRunning_TheLastRunsFile()
    {
        var run = new JobRunState { LogFile = @"D:\logs\ancien.log" };
        run.History.Add(new JobRunRecord { LogFile = @"D:\logs\b.log" });
        run.History.Add(new JobRunRecord { LogFile = @"D:\logs\a.log" });

        Assert.Equal(@"D:\logs\b.log", JobHistory.LogFile(run));
    }

    [Fact]
    public void LogFile_Running_TheCurrentRunsFile_NullIfNoneCouldBeCreated()
    {
        var run = new JobRunState { Status = JobStatus.Running, LogFile = @"D:\logs\c.log" };
        run.History.Add(new JobRunRecord { LogFile = @"D:\logs\b.log" });

        Assert.Equal(@"D:\logs\c.log", JobHistory.LogFile(run));
        run.LogFile = null;
        Assert.Null(JobHistory.LogFile(run));
    }

    [Fact]
    public void LogFile_NoRun_Null()
    {
        Assert.Null(JobHistory.LogFile(new JobRunState()));
    }

    // ------------------------------------------------------------------ Log shown

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));

        public TempFolder() => Directory.CreateDirectory(Path);

        public string File(string name, string text)
        {
            var path = System.IO.Path.Combine(Path, name);
            System.IO.File.WriteAllText(path, text);
            return path;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    [Fact]
    public async Task LogText_AnOlderRun_ItsFile()
    {
        using var temp = new TempFolder();
        var run = new JobRunState { Status = JobStatus.Success, Log = "dernier" };
        run.History.Add(new JobRunRecord { LogFile = temp.File("b.log", "fichier b") });
        run.History.Add(new JobRunRecord { LogFile = temp.File("a.log", "fichier a") });

        Assert.Equal("fichier a", await JobHistory.LogTextAsync(run, run.History[1]));
    }

    [Fact]
    public async Task LogText_LastRunOfThisSession_TheLogInMemory()
    {
        var run = new JobRunState { Status = JobStatus.Success, Log = "en mémoire" };
        run.History.Add(new JobRunRecord { LogFile = null });   // its file could not be created

        Assert.Equal("en mémoire", await JobHistory.LogTextAsync(run, run.History[0]));
    }

    [Fact]
    public async Task LogText_LastRunAfterARestart_ItsFile()
    {
        using var temp = new TempFolder();
        var run = new JobRunState { Status = JobStatus.Success };   // the log is not kept in runs.json
        run.History.Add(new JobRunRecord { LogFile = temp.File("b.log", "fichier b") });

        Assert.Equal("fichier b", await JobHistory.LogTextAsync(run, run.History[0]));
        Assert.Equal("fichier b", await JobHistory.CurrentLogTextAsync(run));
    }

    [Fact]
    public async Task LogText_LastRunWhileAnotherGoes_ItsFile()
    {
        using var temp = new TempFolder();
        var run = new JobRunState { Status = JobStatus.Running, Log = "en cours" };
        run.History.Add(new JobRunRecord { LogFile = temp.File("b.log", "fichier b") });

        Assert.Equal("fichier b", await JobHistory.LogTextAsync(run, run.History[0]));
        Assert.Equal("en cours", await JobHistory.CurrentLogTextAsync(run));
    }

    [Fact]
    public async Task LogText_NoFile_Message()
    {
        var run = new JobRunState();
        run.History.Add(new JobRunRecord());
        run.History.Add(new JobRunRecord());

        Assert.Equal("Aucun fichier journal n'a été enregistré pour cette exécution.", await JobHistory.LogTextAsync(run, run.History[1]));
    }

    [Fact]
    public async Task LogText_FileDeleted_Message()
    {
        using var temp = new TempFolder();
        var path = System.IO.Path.Combine(temp.Path, "supprimé.log");
        var run = new JobRunState();
        run.History.Add(new JobRunRecord { LogFile = path });

        Assert.Equal($"Fichier journal introuvable (supprimé ou déplacé) :\n{path}", await JobHistory.LogTextAsync(run, run.History[0]));
    }

    [Fact]
    public async Task LogText_FileUnreadable_MessageWithTheError()
    {
        using var temp = new TempFolder();   // a folder: cannot be read as a file
        var run = new JobRunState();
        run.History.Add(new JobRunRecord { LogFile = temp.Path });

        Assert.StartsWith($"Impossible de lire le fichier journal :\n{temp.Path}\n\n", await JobHistory.LogTextAsync(run, run.History[0]));
    }

    [Fact]
    public async Task CurrentLogText_NoRun_TheLog()
    {
        Assert.Equal("", await JobHistory.CurrentLogTextAsync(new JobRunState()));
    }

    [Fact]
    public void LogText_NotFromAFile_KnownAtOnce()
    {
        var running = new JobRunState { Status = JobStatus.Running, Log = "en cours" };
        running.History.Add(new JobRunRecord { LogFile = @"D:\logs\b.log" });
        var ended = new JobRunState { Status = JobStatus.Success, Log = "en mémoire" };
        ended.History.Add(new JobRunRecord { LogFile = @"D:\logs\b.log" });
        ended.History.Add(new JobRunRecord());

        Assert.True(JobHistory.CurrentLogTextAsync(running).IsCompleted);   // the current run's log
        Assert.True(JobHistory.CurrentLogTextAsync(new JobRunState()).IsCompleted);   // no run
        Assert.True(JobHistory.LogTextAsync(ended, ended.History[0]).IsCompleted);   // last run of this session
        Assert.True(JobHistory.LogTextAsync(ended, ended.History[1]).IsCompleted);   // no file
    }

    [Fact]
    public void LogTitle_CurrentOrSelectedRun()
    {
        Assert.Equal("Journal", JobHistory.LogTitle(null));
        Assert.Equal("Journal de l'exécution du 07/12 09:30", JobHistory.LogTitle(new JobRunRecord { Ended = When }));
    }
}
