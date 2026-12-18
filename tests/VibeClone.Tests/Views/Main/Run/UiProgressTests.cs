using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using VibeClone.Views.Main.Run;

namespace VibeClone.Tests.Views.Main.Run;

public sealed class UiProgressTests
{
    [AvaloniaFact]
    public void NothingReported_HandledAtOnce()
    {
        Assert.True(new UiProgress<int>(_ => { }).Handled.IsCompleted);
    }

    [AvaloniaFact]
    public void Reported_HandledLaterOnTheUiThread_InOrder()
    {
        var handled = new List<int>();
        var progress = new UiProgress<int>(value =>
        {
            Assert.True(Dispatcher.UIThread.CheckAccess());
            handled.Add(value);
        });

        progress.Report(1);
        progress.Report(2);
        Assert.Empty(handled);
        Assert.False(progress.Handled.IsCompleted);

        Dispatcher.UIThread.RunJobs();

        Assert.Equal([1, 2], handled);
        Assert.True(progress.Handled.IsCompleted);
    }

    [AvaloniaFact]
    public void ReportedFromOtherThreads_AllHandled()
    {
        var handled = new List<int>();
        var progress = new UiProgress<int>(handled.Add);

        Task.WaitAll(Enumerable.Range(0, 4).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 25; i++) progress.Report(t * 100 + i);
        })).ToArray(), TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.True(progress.Handled.IsCompleted);
        Assert.Equal(100, handled.Count);
        // Each thread's reports in the order it gave them
        for (var t = 0; t < 4; t++)
            Assert.Equal(Enumerable.Range(t * 100, 25), handled.Where(v => v / 100 == t));
    }
}
