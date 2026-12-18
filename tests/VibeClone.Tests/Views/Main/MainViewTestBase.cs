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

/// <summary>
/// Headless tests of the main flows through the whole MainView (job list + details + persistence), split per
/// feature (MainView*Tests). Shared setup and helpers here: data lives in a temporary folder, rclone is faked.
/// </summary>
public abstract class MainViewTestBase : IDisposable
{
    protected readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    protected MainView _view = null!;
    protected Window _window = null!;

    public void Dispose()
    {
        // Runs still going hold their log file open: end them first, so the folder can be deleted
        if (_rclone is not null)
        {
            foreach (var run in _rclone.Runs) run.End(new RunOutcome(RunOutcomeKind.Cancelled));
            Dispatcher.UIThread.RunJobs();
        }
        _window?.Close();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    // ------------------------------------------------------------------ Helpers

    /// <summary>Writes jobs.json with the given jobs (name, source).</summary>
    protected void WriteJobs(params (string Name, string Source)[] jobs)
    {
        Directory.CreateDirectory(_folder);
        new JobStore(_folder).SaveAll(jobs.Select(j =>
            new BackupJob(new JobDefinition { Name = j.Name, Source = j.Source, Destination = @"D:\Backup" })));
    }

    /// <summary>rclone of the view opened by <see cref="Start"/>.</summary>
    protected FakeRclone _rclone = null!;

    /// <summary>Opens nothing: says what the view asked to open (log files, logs folder).</summary>
    protected readonly FakeShellLauncher _launcher = new();

    /// <summary>Updates of the view: up to date unless the test says otherwise; nothing downloaded or installed.</summary>
    protected readonly FakeAppUpdater _updater = new();

    /// <summary>
    /// Opens a MainView on the test folder, in a headless window, with a fake rclone (<paramref name="rclone"/>, or one
    /// that is ready and can do everything; not ready at all if <paramref name="rcloneReady"/> is false).
    /// </summary>
    protected void Start(bool rcloneReady = true, FakeRclone? rclone = null)
    {
        _rclone = rclone ?? (rcloneReady ? new FakeRclone() : new FakeRclone { Info = new RcloneInfo(RcloneState.NotFound) });

        _view = new MainView(new JobStore(_folder), new SettingsStore(_folder), _rclone, _launcher, _updater);
        _window = new Window { Content = _view, Width = 1200, Height = 800 };
        _window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Closes the view (as the window does) and opens a new one on the same folder.</summary>
    protected void Restart()
    {
        Assert.True(_view.TrySaveAll(out _));
        _window.Close();
        Start();
    }

    protected JobListView JobList => _view.FindControl<JobListView>("ctlJobList")!;
    protected JobDetailView JobDetail => _view.FindControl<JobDetailView>("ctlJobDetail")!;
    protected NoJobView NoJob => _view.FindControl<NoJobView>("ctlNoJob")!;
    protected SettingsView Settings => _view.FindControl<SettingsView>("ctlSettings")!;

    protected static T Find<T>(Control view, string name) where T : Control => view.FindControl<T>(name)!;

    /// <summary>A control of the job details, in JobDetailView itself or in its Configuration tab (JobConfigView).</summary>
    protected T InDetail<T>(string name) where T : Control =>
        JobDetail.FindControl<T>(name) ?? Find<T>(Find<JobConfigView>(JobDetail, "ctlConfig"), name);

    protected ListBox JobListBox => Find<ListBox>(JobList, "lstJobs");

    /// <summary>Jobs shown in the list, in order.</summary>
    protected List<BackupJob> ListedJobs => JobListBox.Items.OfType<ListBoxItem>().Select(i => (BackupJob)i.Tag!).ToList();

    /// <summary>Texts shown in the list item of a job (name, subtitle).</summary>
    protected List<string?> ItemTexts(BackupJob job) =>
        JobListBox.Items.OfType<ListBoxItem>().Single(i => i.Tag == job)
            .GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

    /// <summary>Names of the jobs saved on disk, read back from jobs.json.</summary>
    protected List<string> SavedNames() => new JobStore(_folder).LoadAll().Jobs.Select(j => j.Definition.Name).ToList();

    protected static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    protected void ClickMenu(string menuItemName)
    {
        InDetail<MenuItem>(menuItemName).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Replaces the text of a job form field by typing, then moves the focus away.</summary>
    protected void TypeInDetail(string textBoxName, string text)
    {
        var textBox = InDetail<TextBox>(textBoxName);
        textBox.Focus();
        textBox.SelectAll();
        _window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        _window.KeyTextInput(text);
        InDetail<Button>("btnPreview").Focus();
        Dispatcher.UIThread.RunJobs();
    }

    protected void Select(BackupJob job)
    {
        JobListBox.SelectedItem = JobListBox.Items.OfType<ListBoxItem>().Single(i => i.Tag == job);
        Dispatcher.UIThread.RunJobs();
    }

    protected void AssertShowsDetailsOf(BackupJob job)
    {
        Assert.True(JobDetail.IsVisible);
        Assert.False(NoJob.IsVisible);
        Assert.False(Settings.IsVisible);
        Assert.Same(job, JobList.SelectedJob);
        Assert.Same(job, JobDetail.CurrentJob);
        Assert.Equal(job.Definition.Name, InDetail<TextBox>("txtJobName").Text);
    }

    protected void AssertEmptyState()
    {
        Assert.True(NoJob.IsVisible);
        Assert.False(JobDetail.IsVisible);
        Assert.False(Settings.IsVisible);
        Assert.Null(JobList.SelectedJob);
    }

    /// <summary>Heading of the only message open over the window.</summary>
    protected string? DialogHeading() =>
        Assert.IsType<MessageDialog>(Assert.Single(_window.OwnedWindows)).FindControl<TextBlock>("lblHeading")!.Text;
}
