using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareRunTrackerTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 10, 0, 0);

    // Folder "d" holding 100 files new in the source
    private readonly CompareEntry _folder;
    private readonly CompareRunTracker _tracker = new();

    public CompareRunTrackerTests()
    {
        _folder = CompareTree.Build(Enumerable.Range(0, 100)
            .Select(i => new CompareItem($"d/f{i:000}", CompareState.LeftOnly, LeftSize: 10, LeftDate: T0))).Single();
        foreach (var file in _folder.Children) file.Action = SyncAction.CopyToRight;
        _tracker.Load(_folder.Files());
    }

    private static FileTransfer Copied(int file) => new($"d/f{file:000}", SyncAction.CopyToRight);

    private CompareEntry File(int i) => _folder.Children[i];

    // ------------------------------------------------------------------ Marking

    [Fact]
    public void MarkDone_TheFilesOfTheReport_UnknownPathsIgnored()
    {
        Assert.True(_tracker.MarkDone([Copied(3), new FileTransfer("ailleurs.txt", SyncAction.CopyToRight)]));

        Assert.Equal(SyncAction.CopyToRight, File(3).Done);
        Assert.Null(File(4).Done);
    }

    [Fact]
    public void MarkDone_NoKnownFile_False()
    {
        Assert.False(_tracker.MarkDone([new FileTransfer("ailleurs.txt", SyncAction.CopyToRight)]));
        Assert.False(_tracker.MarkDone([]));
    }

    [Fact]
    public void Load_AnotherComparison_TheOldFilesNoLongerMarked()
    {
        var other = CompareTree.Build([new CompareItem("x.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: T0)]);
        _tracker.Load(other);

        Assert.False(_tracker.MarkDone([Copied(3)]));
        Assert.True(_tracker.MarkDone([new FileTransfer("x.txt", SyncAction.CopyToRight)]));
    }

    [Fact]
    public void Clear_ForgetsTheFiles_NotTheRun()
    {
        _tracker.SetRunning(true);

        _tracker.Clear();

        Assert.False(_tracker.MarkDone([Copied(3)]));
        Assert.True(_tracker.IsRunning);
    }

    [Fact]
    public void SetRunning_FalseIfUnchanged()
    {
        Assert.False(_tracker.SetRunning(false));
        Assert.True(_tracker.SetRunning(true));
        Assert.False(_tracker.SetRunning(true));
        Assert.True(_tracker.IsRunning);
    }

    // ------------------------------------------------------------------ Transfers

    [Fact]
    public void Transfers_SlowOneShownOnItsRow()
    {
        var progress = new FileProgress("d/f003", 5, 10);
        _tracker.UpdateTransfers([progress], T0);
        _tracker.UpdateTransfers([progress], T0 + CompareTransfers.SlowAfter);

        Assert.Equal(new CompareTransfer(5, 10, SyncAction.CopyToRight, 1), _tracker.TransferOf(File(3)));
        Assert.Null(_tracker.TransferOf(File(4)));
    }

    [Fact]
    public void Transfers_ForgottenWhenARunStartsOrEnds()
    {
        var progress = new FileProgress("d/f003", 5, 10);
        _tracker.UpdateTransfers([progress], T0);
        _tracker.UpdateTransfers([progress], T0 + CompareTransfers.SlowAfter);

        _tracker.SetRunning(true);

        Assert.Null(_tracker.TransferOf(File(3)));
    }

    [Fact]
    public void MarkDone_EmptyFolder_ByItsPathWithASlash()
    {
        var empty = CompareTree.Build([CompareItem.Folder("vide", onLeft: true, onRight: false)]).Single();
        var tracker = new CompareRunTracker();
        tracker.Load(empty.Files());

        Assert.False(tracker.MarkDone([new FileTransfer("vide", SyncAction.CopyToRight)]));
        Assert.True(tracker.MarkDone([FileTransfer.Folder("vide", SyncAction.CopyToRight)]));
        Assert.Equal(SyncAction.CopyToRight, empty.Done);
        Assert.True(empty.OnRight);
    }
}
