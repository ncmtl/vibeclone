using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

// Headless UI tests of the "Exécutions" tab: history rows and log.
public class JobRunsViewTests
{
    private readonly JobRunsView _view = new();
    private readonly Window _window;
    private readonly List<string> _logFilesRequested = new();

    public JobRunsViewTests()
    {
        _view.LogFileRequested.Subscribe(_logFilesRequested.Add);
        _window = new Window { Content = _view, Width = 1000, Height = 700 };
        _window.Show();
    }

    private List<object?> HistoryItems => _view.FindControl<ListBox>("lstHistory")!.Items.Cast<object?>().ToList();

    private TextBox Log => _view.FindControl<TextBox>("txtLog")!;

    private static List<TextBlock> Cells(object? row) => ((Grid)row!).GetLogicalChildren().OfType<TextBlock>().ToList();

    [AvaloniaFact]
    public void Load_OneRowPerRun_NewestFirst()
    {
        var run = new JobRunState { Log = "journal" };
        run.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 30, 0), Duration = TimeSpan.FromSeconds(8), Result = RunResult.Error, Files = 0, Bytes = 0, ExitCode = 1, Message = "injoignable" });
        run.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 6, 9, 30, 0), Result = RunResult.Success });

        _view.Load(run);

        Assert.Equal(2, HistoryItems.Count);
        Assert.Equal(["07/12 09:30", "Erreur", "8 s", "0 fichier", "0 o", "injoignable (code 1)"], Cells(HistoryItems[0]).Select(t => t.Text));
        Assert.Equal("journal", Log.Text);
    }

    [AvaloniaFact]
    public void Load_OutcomeInItsStatusColor()
    {
        var run = new JobRunState();
        run.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 30, 0), Result = RunResult.Success });

        _view.Load(run);

        var outcome = Cells(HistoryItems[0])[1];
        Assert.Equal(JobDisplay.StatusColor(JobStatus.Success), ((ISolidColorBrush)outcome.Foreground!).Color);
        Assert.Equal(FontWeight.SemiBold, outcome.FontWeight);
    }

    [AvaloniaFact]
    public void Load_NoRun_Message()
    {
        _view.Load(new JobRunState());

        Assert.Equal("Aucune exécution pour l'instant.", Assert.IsType<TextBlock>(Assert.Single(HistoryItems)).Text);
    }

    [AvaloniaFact]
    public void Load_AnotherJob_ReplacesTheRows()
    {
        var first = new JobRunState();
        first.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 30, 0), Result = RunResult.Success });
        _view.Load(first);

        _view.Load(new JobRunState());

        Assert.IsType<TextBlock>(Assert.Single(HistoryItems));
    }

    [AvaloniaFact]
    public void RefreshLog_NewLines_CaretAtTheEnd()
    {
        var run = new JobRunState { Log = "ligne 1\n" };
        _view.Load(run);

        run.AppendLog("ligne 2");
        _view.RefreshLog();

        Assert.Equal("ligne 1\nligne 2\n", Log.Text);
        Assert.Equal(Log.Text!.Length, Log.CaretIndex);
    }

    [AvaloniaFact]
    public void RefreshLog_Unchanged_CaretLeftWhereItIs()
    {
        _view.Load(new JobRunState { Log = "ligne 1\nligne 2\n" });
        Log.CaretIndex = 3;

        _view.RefreshLog();

        Assert.Equal(3, Log.CaretIndex);
    }

    [AvaloniaFact]
    public async Task RefreshLog_AgainSoonAfter_LinesShownTogetherAtTheEndOfTheWait()
    {
        var run = new JobRunState { Log = "ligne 1\n" };
        _view.Load(run);
        run.AppendLog("ligne 2");
        _view.RefreshLog();

        run.AppendLog("ligne 3");
        _view.RefreshLog();
        run.AppendLog("ligne 4");
        _view.RefreshLog();
        Assert.Equal("ligne 1\nligne 2\n", Log.Text);

        await WaitForTheLogRefresh();

        Assert.Equal("ligne 1\nligne 2\nligne 3\nligne 4\n", Log.Text);
        Assert.Equal(Log.Text!.Length, Log.CaretIndex);
    }

    [AvaloniaFact]
    public async Task RefreshLog_Waiting_ThenAnotherJobLoaded_ItsLogStays()
    {
        var run = new JobRunState { Log = "ligne 1\n" };
        _view.Load(run);
        _view.RefreshLog();
        run.AppendLog("ligne 2");
        _view.RefreshLog();

        _view.Load(new JobRunState { Log = "autre job\n" });
        await WaitForTheLogRefresh();

        Assert.Equal("autre job\n", Log.Text);
    }

    /// <summary>Lets the wait between two refreshes of the running log pass, and the UI thread handle its end.</summary>
    private static async Task WaitForTheLogRefresh()
    {
        await Task.Delay(JobRunsView.LogRefreshInterval * 2, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
    }

    // ------------------------------------------------------------------ Log files

    private static JobRunRecord Record(int day, string? logFile) =>
        new() { Ended = new DateTime(2026, 12, day, 9, 30, 0), Result = RunResult.Success, LogFile = logFile };

    /// <summary>Double-clicks the middle of a history row with the mouse.</summary>
    private void DoubleClick(object? row)
    {
        var control = (Control)row!;
        Dispatcher.UIThread.RunJobs();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), _window)!.Value;
        for (var i = 0; i < 2; i++)
        {
            _window.MouseDown(point, MouseButton.Left);
            _window.MouseUp(point, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void OpenLogFile_TheLastRunsFile()
    {
        var run = new JobRunState();
        run.History.Add(Record(7, @"D:\logs\b.log"));
        run.History.Add(Record(6, @"D:\logs\a.log"));
        _view.Load(run);

        var button = _view.FindControl<Button>("btnOpenLogFile")!;
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal([@"D:\logs\b.log"], _logFilesRequested);
    }

    [AvaloniaFact]
    public void OpenLogFile_LastRunWithoutFile_Disabled()
    {
        var run = new JobRunState();
        run.History.Add(Record(7, null));
        run.History.Add(Record(6, @"D:\logs\a.log"));

        _view.Load(run);

        Assert.False(_view.FindControl<Button>("btnOpenLogFile")!.IsEnabled);
    }

    [AvaloniaFact]
    public void OpenLogFile_RunStartedAfterTheLoad_EnabledWithTheLog()
    {
        var run = new JobRunState();
        _view.Load(run);
        Assert.False(_view.FindControl<Button>("btnOpenLogFile")!.IsEnabled);

        run.Status = JobStatus.Running;
        run.LogFile = @"D:\logs\c.log";
        run.AppendLog("ligne");
        _view.RefreshLog();

        Assert.True(_view.FindControl<Button>("btnOpenLogFile")!.IsEnabled);
    }

    [AvaloniaFact]
    public void DoubleClickOnAHistoryRow_OpensThatRunsFile()
    {
        var run = new JobRunState();
        run.History.Add(Record(7, @"D:\logs\b.log"));
        run.History.Add(Record(6, @"D:\logs\a.log"));
        _view.Load(run);

        DoubleClick(HistoryItems[1]);

        Assert.Equal([@"D:\logs\a.log"], _logFilesRequested);
        Assert.NotNull(ToolTip.GetTip((Control)HistoryItems[1]!));
    }

    // ------------------------------------------------------------------ Log of a run of the history

    private TextBlock LogTitle => _view.FindControl<TextBlock>("lblLog")!;

    /// <summary>Clicks the middle of a history row with the mouse.</summary>
    private void Click(object? row)
    {
        var control = (Control)row!;
        Dispatcher.UIThread.RunJobs();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), _window)!.Value;
        _window.MouseDown(point, MouseButton.Left);
        _window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until the log shows <paramref name="expected"/>: a log file is read off the UI thread (fails after 5 s).</summary>
    private async Task LogShows(string expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (Log.Text == expected) return;
            if (timeout.IsCancellationRequested) Assert.Equal(expected, Log.Text);
            await Task.Delay(10, CancellationToken.None);
        }
    }

    /// <summary>Lets a log file read started before end (it is local and small: well within this time).</summary>
    private static async Task LetPendingReadsEnd()
    {
        await Task.Delay(JobRunsView.SlowLogRead * 2, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A run state whose 2 runs have their log in a file of a temporary folder (deleted with it).</summary>
    private sealed class TwoRunsWithFiles : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));

        public TwoRunsWithFiles()
        {
            Directory.CreateDirectory(_folder);
            Run.History.Add(Record(7, Write("b.log", "journal b\n")));
            Run.History.Add(Record(6, Write("a.log", "journal a\n")));
        }

        public JobRunState Run { get; } = new() { Status = JobStatus.Success, Log = "journal b\n" };

        private string Write(string name, string text)
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, text);
            return path;
        }

        public void Dispose() => Directory.Delete(_folder, recursive: true);
    }

    [AvaloniaFact]
    public void Load_NothingSelected_TheLastRunsLog()
    {
        using var runs = new TwoRunsWithFiles();

        _view.Load(runs.Run);

        Assert.Equal("Journal", LogTitle.Text);
        Assert.Equal("journal b\n", Log.Text);
    }

    [AvaloniaFact]
    public async Task ClickOnAHistoryRow_ShowsThatRunsLog_AndOpensItsFile()
    {
        using var runs = new TwoRunsWithFiles();
        _view.Load(runs.Run);

        Click(HistoryItems[1]);

        Assert.Equal("Journal de l'exécution du 06/12 09:30", LogTitle.Text);
        await LogShows("journal a\n");
        Assert.Equal(0, Log.CaretIndex);
        _view.FindControl<Button>("btnOpenLogFile")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([runs.Run.History[1].LogFile!], _logFilesRequested);
    }

    [AvaloniaFact]
    public void ClickOnTheSelectedRowAgain_BackToTheLastRunsLog()
    {
        using var runs = new TwoRunsWithFiles();
        _view.Load(runs.Run);
        Click(HistoryItems[1]);

        Click(HistoryItems[1]);

        Assert.Equal("Journal", LogTitle.Text);
        Assert.Equal("journal b\n", Log.Text);
    }

    [AvaloniaFact]
    public async Task AnotherLogAskedForWhileAFileIsRead_TheFileDoesNotReplaceIt()
    {
        using var runs = new TwoRunsWithFiles();
        _view.Load(runs.Run);

        var history = _view.FindControl<ListBox>("lstHistory")!;
        history.SelectedItem = HistoryItems[1];   // its file starts being read
        history.SelectedItem = null;              // back to the last run's log, in memory: shown at once
        Assert.Equal("journal b\n", Log.Text);
        await LetPendingReadsEnd();

        Assert.Equal("Journal", LogTitle.Text);
        Assert.Equal("journal b\n", Log.Text);
    }

    [AvaloniaFact]
    public async Task LastRunsFileBeingRead_ThenARunStarts_ItsLogStays()
    {
        using var runs = new TwoRunsWithFiles();
        var run = runs.Run;
        run.Log = "";   // after a restart: the last run's log is read from its file
        _view.Load(run);

        run.Status = JobStatus.Running;
        run.StartedAt = new DateTime(2026, 12, 8, 11, 0, 0);
        run.Log = "nouveau\n";
        _view.RefreshLog();
        await LetPendingReadsEnd();

        Assert.Equal("nouveau\n", Log.Text);
    }

    [AvaloniaFact]
    public async Task Load_AfterARestart_TheLastRunsLogReadFromItsFile()
    {
        using var runs = new TwoRunsWithFiles();
        runs.Run.Log = "";

        _view.Load(runs.Run);

        await LogShows("journal b\n");
    }

    [AvaloniaFact]
    public void ClickOnARowWithoutFile_SaysSo_OpenLogFileDisabled()
    {
        var run = new JobRunState { Status = JobStatus.Success, Log = "dernier\n" };
        run.History.Add(Record(7, null));
        run.History.Add(Record(6, null));
        _view.Load(run);

        Click(HistoryItems[1]);

        Assert.Equal("Aucun fichier journal n'a été enregistré pour cette exécution.", Log.Text);
        Assert.False(_view.FindControl<Button>("btnOpenLogFile")!.IsEnabled);
    }

    [AvaloniaFact]
    public async Task RunGoing_SelectedRunsLogStays_UntilAnotherRunStarts()
    {
        using var runs = new TwoRunsWithFiles();
        var run = runs.Run;
        run.Status = JobStatus.Running;
        run.StartedAt = new DateTime(2026, 12, 8, 10, 0, 0);
        run.Log = "en cours\n";
        _view.Load(run);
        Click(HistoryItems[1]);
        await LogShows("journal a\n");

        run.AppendLog("ligne");
        _view.RefreshLog();
        Assert.Equal("journal a\n", Log.Text);

        // That run ends, another one starts: its log replaces the selected run's
        run.StartedAt = new DateTime(2026, 12, 8, 11, 0, 0);
        run.Log = "nouveau\n";
        _view.RefreshLog();

        Assert.Equal("Journal", LogTitle.Text);
        Assert.Equal("nouveau\n", Log.Text);
        Assert.Null(_view.FindControl<ListBox>("lstHistory")!.SelectedItem);
    }

    [AvaloniaFact]
    public void DoubleClickOnARowWithoutFile_Nothing()
    {
        var run = new JobRunState();
        run.History.Add(Record(7, null));
        _view.Load(run);

        DoubleClick(HistoryItems[0]);

        Assert.Empty(_logFilesRequested);
        Assert.Null(ToolTip.GetTip((Control)HistoryItems[0]!));
    }
}
