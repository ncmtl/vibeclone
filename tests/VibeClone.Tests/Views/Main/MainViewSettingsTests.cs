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
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView: the settings screen, the preview column widths it saves, the simulated rclone note.</summary>
public sealed class MainViewSettingsTests : MainViewTestBase
{
    // ------------------------------------------------------------------ Settings

    [AvaloniaFact]
    public void Language_Chosen_Saved()
    {
        Start();
        Click(Find<Button>(JobList, "btnSettings"));

        Find<ComboBox>(Settings, "cboLanguage").SelectedIndex = 2;

        Assert.Equal("fr", new SettingsStore(_folder).ReadLanguage());
    }

    [AvaloniaFact]
    public void Settings_ReplaceDetailsUntilAJobIsSelected()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        var settingsButton = Find<Button>(JobList, "btnSettings");

        Click(settingsButton);

        Assert.True(Settings.IsVisible);
        Assert.False(JobDetail.IsVisible);
        Assert.False(NoJob.IsVisible);
        Assert.Null(JobList.SelectedJob);
        Assert.Contains("accent", settingsButton.Classes);

        Select(ListedJobs[0]);

        AssertShowsDetailsOf(ListedJobs[0]);
        Assert.DoesNotContain("accent", settingsButton.Classes);
    }

    [AvaloniaFact]
    public void Settings_EditFieldBeforeOpeningThem_JobSaved()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        var source = InDetail<TextBox>("txtSource");
        source.Focus();
        source.SelectAll();
        _window.KeyTextInput(@"E:\Photos");

        Click(Find<Button>(JobList, "btnSettings"));

        Assert.Equal(@"E:\Photos", new JobStore(_folder).LoadAll().Jobs[0].Definition.Source);
    }

    // ------------------------------------------------------------------ Preview column widths

    private Grid CompareHeader => Find<Grid>(Find<CompareView>(JobDetail, "ctlCompare"), "grdCompareHeader");

    /// <summary>Size and date widths of the preview header (source side).</summary>
    private (double Size, double Date) HeaderWidths() =>
        (CompareHeader.ColumnDefinitions[1].Width.Value, CompareHeader.ColumnDefinitions[2].Width.Value);

    /// <summary>Opens the preview and drags the source side's size handle by dx pixels with the mouse.</summary>
    private void DragSizeHandle(double dx)
    {
        Click(InDetail<Button>("btnPreview"));
        var handle = CompareHeader.Children.OfType<Border>().First(b => b.Cursor is not null);
        var start = handle.TranslatePoint(new Point(handle.Bounds.Width / 2, handle.Bounds.Height / 2), _window)!.Value;
        _window.MouseDown(start, MouseButton.Left);
        _window.MouseMove(start + new Point(dx, 0), RawInputModifiers.LeftMouseButton);
        _window.MouseUp(start + new Point(dx, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void PreviewColumns_SavedWidthsUsedAtStart()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        new SettingsStore(_folder).Save(new AppSettings { PreviewSizeColumnWidth = 90, PreviewDateColumnWidth = 140 });

        Start();

        Assert.Equal((90, 140), HeaderWidths());
    }

    [AvaloniaFact]
    public void PreviewColumns_Resized_SavedAndKeptAfterRestart()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        DragSizeHandle(-25);

        var saved = new SettingsStore(_folder).Load().Settings;
        Assert.Equal((95, 120), (saved.PreviewSizeColumnWidth, saved.PreviewDateColumnWidth));
        Restart();
        Assert.Equal((95, 120), HeaderWidths());
    }

    [AvaloniaFact]
    public void PreviewColumns_KeptWhenAnotherSettingChanges()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        DragSizeHandle(-25);

        Click(Find<Button>(JobList, "btnSettings"));
        var logs = Find<TextBox>(Settings, "txtLogsFolder");
        logs.Focus();
        _window.KeyTextInput(@"E:\Journaux");
        Find<TextBox>(Settings, "txtRclonePath").Focus();
        Dispatcher.UIThread.RunJobs();

        var saved = new SettingsStore(_folder).Load().Settings;
        Assert.Equal(@"E:\Journaux", saved.LogsFolder);
        Assert.Equal(95, saved.PreviewSizeColumnWidth);
    }

    // ------------------------------------------------------------------ Window

    [AvaloniaFact]
    public void Window_NeverSaved_Null()
    {
        Start();

        Assert.Null(_view.SavedWindowPlacement);
    }

    [AvaloniaFact]
    public void Window_Saved_WrittenAndGivenBackAtTheNextStart()
    {
        Start();
        var placement = new WindowPlacement(200, 100, 1300, 800, WindowMode.Maximized);

        _view.SaveWindowPlacement(placement);

        Assert.Equal(placement, new SettingsStore(_folder).Load().Settings.Window);
        Restart();
        Assert.Equal(placement, _view.SavedWindowPlacement);
    }

    [AvaloniaFact]
    public void Window_KeptWhenASettingChanges()
    {
        new SettingsStore(_folder).Save(new AppSettings { Window = new WindowPlacement(200, 100, 1300, 800, WindowMode.Normal) });
        Start();

        Click(Find<Button>(JobList, "btnSettings"));
        Find<TextBox>(Settings, "txtLogsFolder").Focus();
        _window.KeyTextInput(@"E:\Journaux");
        Find<TextBox>(Settings, "txtRclonePath").Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1300, new SettingsStore(_folder).Load().Settings.Window!.Width);
    }

    // ------------------------------------------------------------------ Simulated rclone

    [AvaloniaFact]
    public void Mock_NoteUnderTheJobListAndInTheSettings()
    {
        Start(rclone: new FakeRclone { IsMock = true });

        var note = Find<Border>(JobList, "pnlMockNote");
        Assert.True(note.IsVisible);
        Assert.Equal(RcloneDisplay.MockNote, Find<TextBlock>(JobList, "lblMockNote").Text);
        Assert.Contains("VIBECLONE_RCLONE=mock", (string)ToolTip.GetTip(note)!);

        Click(Find<Button>(JobList, "btnSettings"));
        Assert.True(Find<Border>(Settings, "pnlMockNote").IsVisible);
        Assert.Equal(RcloneDisplay.SettingsMockNote, Find<TextBlock>(Settings, "lblMockNote").Text);
    }

    [AvaloniaFact]
    public void RealRclone_NoNote()
    {
        Start();

        Assert.False(Find<Border>(JobList, "pnlMockNote").IsVisible);
        Assert.False(Find<Border>(Settings, "pnlMockNote").IsVisible);
    }
}
