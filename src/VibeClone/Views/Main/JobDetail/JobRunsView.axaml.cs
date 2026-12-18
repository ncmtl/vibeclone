using System;
using System.Diagnostics;
using System.Reactive;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VibeClone.Localization;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// "Runs" tab of a job: history of its runs (newest first) and log of the run selected in it (read from its file),
/// otherwise of the current or last run; the file of the log shown can be opened (as can the file of a run of the
/// history, by double-clicking it, and the folder of the job's logs).
/// </summary>
public partial class JobRunsView : UserControl
{
    private readonly Subject<string> _logFileRequested = new();
    private readonly Subject<Unit> _logsFolderRequested = new();

    // Run state shown: its log file changes when a run starts.
    private JobRunState? _run;
    // Run of the history whose log is shown (null: the current / last run's).
    private JobRunRecord? _selected;
    // Start of the run seen last: when another one starts, its log replaces the selected run's.
    private DateTime? _seenStart;

    // The running log is shown at most once per LogRefreshInterval: the lines that come meanwhile wait for the timer.
    private readonly LogRefreshPacer _logPacer = new(LogRefreshInterval);
    private readonly DispatcherTimer _logTimer = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    // Log asked for last (ShowLog, ShowRunLog): a log file read for an earlier one is dropped.
    private int _logShown;

    /// <summary>Shortest time between two refreshes of the running log.</summary>
    public static readonly TimeSpan LogRefreshInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>How long a log file may take to be read before "Lecture du fichier journal…" is shown.</summary>
    public static readonly TimeSpan SlowLogRead = TimeSpan.FromMilliseconds(200);

    public JobRunsView()
    {
        InitializeComponent();
        _logTimer.Tick += (_, _) => ShowRunLog();
        UpdateLogFileButton();
    }

    /// <summary>A log file to open (path).</summary>
    public IObservable<string> LogFileRequested => _logFileRequested;

    /// <summary>The folder of the job's logs to open.</summary>
    public IObservable<Unit> LogsFolderRequested => _logsFolderRequested;

    /// <summary>Shows the history and the log of a job.</summary>
    public void Load(JobRunState run)
    {
        _run = run;
        _seenStart = run.StartedAt;
        _selected = null;
        lstHistory.Items.Clear();
        foreach (var entry in run.History)
            lstHistory.Items.Add(CreateHistoryRow(entry));
        if (run.History.Count == 0)
            lstHistory.Items.Add(new TextBlock { Text = Strings.Runs_Empty, Opacity = 0.65 });
        ShowLog();
    }

    /// <summary>
    /// Follows the log of the running job: new lines shown, caret (and scroll) at the end; at most once per
    /// <see cref="LogRefreshInterval"/>, the lines that come meanwhile shown together at the end of the wait. The log
    /// of a run selected in the history stays, unless a run started since: its log is then shown.
    /// </summary>
    public void RefreshLog()
    {
        if (_run is { Status: JobStatus.Running } && _run.StartedAt != _seenStart)
        {
            _seenStart = _run.StartedAt;
            lstHistory.SelectedItem = null;   // shows the current run's log
        }
        UpdateLogFileButton();
        if (_selected is not null || _logTimer.IsEnabled) return;   // already waiting: the lines will come with it
        var wait = _logPacer.Wait(_clock.Elapsed);
        if (wait == TimeSpan.Zero)
        {
            ShowRunLog();
            return;
        }
        _logTimer.Interval = wait;
        _logTimer.Start();
    }

    /// <summary>Shows the log of the current / last run as it is now, caret at the end (unless it did not change).</summary>
    private void ShowRunLog()
    {
        _logTimer.Stop();
        if (_run is null || _selected is not null) return;
        _logShown++;   // a log file still being read must not replace it
        _logPacer.Shown(_clock.Elapsed);
        var log = _run.Log;
        if (txtLog.Text == log) return;
        txtLog.Text = log;
        txtLog.CaretIndex = log.Length;
    }

    /// <summary>
    /// Shows the log of the selected run, or of the current / last one, with its title. A log file is read off the UI
    /// thread: the text shown stays until it is read, then "Lecture du fichier journal…" if that takes more than
    /// <see cref="SlowLogRead"/>; once read, it is shown only if no other log was asked for meanwhile.
    /// </summary>
    private async void ShowLog()
    {
        _logTimer.Stop();
        var shown = ++_logShown;
        lblLog.Text = JobHistory.LogTitle(_selected);
        UpdateLogFileButton();
        var text = _run is null ? Task.FromResult("")
            : _selected is null ? JobHistory.CurrentLogTextAsync(_run) : JobHistory.LogTextAsync(_run, _selected);
        if (!text.IsCompleted && await Task.WhenAny(text, Task.Delay(SlowLogRead)) != text && shown == _logShown)
            txtLog.Text = LogMessages.Reading;
        var log = await text;
        if (shown != _logShown) return;
        txtLog.Text = log;
        txtLog.CaretIndex = 0;
    }

    /// <summary>Log file of the run shown: the selected one's, otherwise the current / last run's.</summary>
    private string? ShownLogFile() => _selected is not null ? _selected.LogFile : _run is null ? null : JobHistory.LogFile(_run);

    private void UpdateLogFileButton() => btnOpenLogFile.IsEnabled = ShownLogFile() is not null;

    /// <summary>Row of the history: date, outcome (in its status color), duration, files, size, detail (see JobHistory).</summary>
    private static Control CreateHistoryRow(JobRunRecord entry)
    {
        var parts = JobHistory.Cells(entry);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,120,70,120,90,*"), Tag = entry, Background = Brushes.Transparent };
        if (entry.LogFile is not null) ToolTip.SetTip(grid, Strings.Runs_OpenLogTip);
        for (var i = 0; i < parts.Length; i++)
        {
            var text = new TextBlock { Text = parts[i], VerticalAlignment = VerticalAlignment.Center };
            if (i == 1)
            {
                text.FontWeight = FontWeight.SemiBold;
                text.Foreground = new SolidColorBrush(JobDisplay.StatusColor(JobHistory.OutcomeStatus(entry.Result)));
            }
            if (i >= 2) text.Opacity = 0.75;
            Grid.SetColumn(text, i);
            grid.Children.Add(text);
        }
        return grid;
    }

    private void btnOpenLogFile_Click(object? sender, RoutedEventArgs e)
    {
        if (ShownLogFile() is { } path) _logFileRequested.OnNext(path);
    }

    private void lstHistory_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var selected = (lstHistory.SelectedItem as Control)?.Tag as JobRunRecord;
        if (selected == _selected) return;
        _selected = selected;
        ShowLog();
    }

    private void btnOpenLogsFolder_Click(object? sender, RoutedEventArgs e) => _logsFolderRequested.OnNext(Unit.Default);

    private void lstHistory_DoubleTapped(object? sender, TappedEventArgs e)
    {
        // The row double-clicked: the history grid holding the element under the pointer
        for (var element = e.Source as Visual; element is not null && element != lstHistory; element = element.GetVisualParent())
            if (element is Grid { Tag: JobRunRecord { LogFile: { } path } })
            {
                _logFileRequested.OnNext(path);
                return;
            }
    }
}
