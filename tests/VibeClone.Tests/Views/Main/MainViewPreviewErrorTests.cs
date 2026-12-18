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

/// <summary>MainView: the preview when rclone cannot compare: missing, too old, or failing.</summary>
public sealed class MainViewPreviewErrorTests : MainViewPreviewTestBase
{
    [AvaloniaFact]
    public void Preview_RcloneCannotCompareYet_MessageAndNothingShown()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rclone: new FakeRclone { CanCompare = false });

        Click(InDetail<Button>("btnPreview"));

        Assert.Empty(_rclone.Compared);
        Assert.Equal("Aperçu pas encore disponible", DialogHeading());
        Assert.NotSame(InDetail<TabItem>("tabPreview"), InDetail<TabControl>("tabDetail").SelectedItem);
    }

    [AvaloniaFact]
    public void Preview_RcloneMissing_MessageAndNotCompared()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rcloneReady: false);

        Click(InDetail<Button>("btnPreview"));

        Assert.Empty(_rclone.Compared);
        Assert.Equal("rclone introuvable", DialogHeading());
    }

    [AvaloniaFact]
    public void Preview_ComparisonFails_RclonesMessage_NothingShown()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        _rclone.CompareError = "Impossible de lire la source : directory not found";

        Click(InDetail<Button>("btnPreview"));

        Assert.Equal("Aperçu impossible", DialogHeading());
        var dialog = Assert.IsType<MessageDialog>(Assert.Single(_window.OwnedWindows));
        Assert.Equal("Impossible de lire la source : directory not found", dialog.FindControl<TextBlock>("lblMessage")!.Text);
        Assert.Empty(CompareRows.Children);
    }

    [AvaloniaFact]
    public void Run_ComparisonFails_FailedWithRclonesMessage_NotRun()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        _rclone.CompareError = "Impossible de lire la source : directory not found";

        Click(InDetail<Button>("btnRun"));
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(_rclone.Runs);
        Assert.Equal(JobStatus.Error, ListedJobs[0].RunState.Status);
        Assert.Contains("Impossible de lire la source : directory not found", ListedJobs[0].RunState.Log);
        Assert.Empty(_window.OwnedWindows);
    }
}
