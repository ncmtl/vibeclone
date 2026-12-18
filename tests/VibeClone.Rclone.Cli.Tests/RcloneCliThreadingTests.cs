using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// RcloneCli called from the UI thread (a context of its own): what it does once rclone answers runs elsewhere, never
/// posted back to that context. The fake processes answer later, from another thread, like real ones.
/// </summary>
public sealed class RcloneCliThreadingTests : RcloneCliTestBase
{
    private readonly RecordingSynchronizationContext _uiContext = new();

    /// <summary>Each process started writes these lines, then ends with 0, a little later and from the thread pool.</summary>
    private void AnswerLater(Func<FakeRcloneProcess, (string[] Output, string[] Log)> answer) =>
        _runner.OnStart = process => _ = Task.Run(async () =>
        {
            await Task.Delay(20);
            var (output, log) = answer(process);
            process.Log(log);
            process.Output(output);
            process.Exit(0);
        });

    [Fact]
    public async Task Compare_FromTheUiContext_NothingPostedBackToIt()
    {
        var rclone = await Ready();
        AnswerLater(process => process.Arguments[0] == "backend"
            ? (["""{"Name": "local", "Precision": 100, "Hashes": ["md5"]}"""], [])
            : (["[", """{"Path":"a.txt","Name":"a.txt","Size":3,"ModTime":"2026-12-01T10:00:00+01:00","IsDir":false}""", "]"], []));

        var items = await _uiContext.Start(() => rclone.CompareAsync(Job, Token)).WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(CompareState.Equal, Assert.Single(items).State);
        Assert.Equal(0, _uiContext.Posts);
    }

    [Fact]
    public async Task Run_FromTheUiContext_NothingPostedBackToIt()
    {
        var rclone = await Ready();
        var reports = new Reports();
        AnswerLater(_ => ([], ["2026/12/10 14:05:31 INFO  : a.txt: Copied (new)"]));

        var outcome = await _uiContext.Start(() => rclone.RunAsync(Job, null, reports, Token)).WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(RunOutcomeKind.Completed, outcome.Kind);
        Assert.Contains("2026/12/10 14:05:31 INFO  : a.txt: Copied (new)", reports.Lines);
        Assert.Equal(0, _uiContext.Posts);
    }
}
