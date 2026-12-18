using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView: "Annuler" while rclone compares for a preview.</summary>
public sealed class MainViewPreviewCancelTests : MainViewPreviewTestBase
{
    private CompareView Compare => Find<CompareView>(JobDetail, "ctlCompare");

    private void StartWithJobs(params (string Name, string Source)[] jobs)
    {
        WriteJobs(jobs);
        Start();
    }

    private void StartComparing()
    {
        _rclone.CompareHold = new TaskCompletionSource();
        Click(InDetail<Button>("btnPreview"));
        Assert.True(Compare.IsComparing);
    }

    private void Cancel()
    {
        Click(Find<Button>(Compare, "btnCancelComparing"));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Cancel_NoPreview_NoMessage_ButtonsBack()
    {
        StartWithJobs(("Photos", @"C:\Photos"));
        StartComparing();

        Cancel();

        Assert.False(Compare.IsComparing);
        Assert.Null(Compare.Preview);
        Assert.True(InDetail<Button>("btnPreview").IsEnabled);
        Assert.True(InDetail<Button>("btnRun").IsEnabled);
        Assert.Empty(_window.OwnedWindows);
    }

    [AvaloniaFact]
    public void Cancel_PreviousPreviewShownAgain()
    {
        StartWithJobs(("Photos", @"C:\Photos"));
        Click(InDetail<Button>("btnPreview"));
        var previous = Compare.Preview;
        Assert.NotNull(previous);
        StartComparing();

        Cancel();

        Assert.Same(previous, Compare.Preview);
    }

    [AvaloniaFact]
    public void Cancel_ThenPreviewAgain_Shown()
    {
        StartWithJobs(("Photos", @"C:\Photos"));
        StartComparing();
        Cancel();

        _rclone.CompareHold = null;
        Click(InDetail<Button>("btnPreview"));

        Assert.NotNull(Compare.Preview);
    }

    [AvaloniaFact]
    public void Cancel_OnlyTheDisplayedJob()
    {
        StartWithJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Documents"));
        StartComparing();
        Select(ListedJobs[1]);
        StartComparing();

        Cancel();

        Assert.False(Compare.IsComparing);
        Select(ListedJobs[0]);
        Assert.True(Compare.IsComparing);
    }

    [AvaloniaFact]
    public void JobDeleted_ComparisonCancelled()
    {
        StartWithJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Documents"));
        StartComparing();
        var job = ListedJobs[0];

        ClickMenu("mnuDelete");
        Dispatcher.UIThread.RunJobs();
        _rclone.CompareHold!.SetResult();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(JobDetail.PreviewPlan(job));
    }

    [AvaloniaFact]
    public void CancelPreviews_AllCancelled()
    {
        StartWithJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Documents"));
        StartComparing();
        Select(ListedJobs[1]);
        StartComparing();

        _view.CancelPreviews();
        Dispatcher.UIThread.RunJobs();

        Assert.False(Compare.IsComparing);
        Select(ListedJobs[0]);
        Assert.False(Compare.IsComparing);
    }
}
