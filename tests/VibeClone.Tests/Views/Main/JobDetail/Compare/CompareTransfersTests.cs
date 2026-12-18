using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareTransfersTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 10, 0, 0);
    private readonly CompareTransfers _transfers = new();

    private static FileProgress Video(long done) => new("Vidéos/film.mp4", done, 1_000);

    [Fact]
    public void Unknown_NothingShown()
    {
        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0));
    }

    [Fact]
    public void JustStarted_NotShown_QuickFilesGetNoBar()
    {
        _transfers.Update([Video(100)], T0);

        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0));
        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0 + CompareTransfers.SlowAfter - TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public void InFlightLongEnough_ShownWithItsLatestProgress()
    {
        _transfers.Update([Video(100)], T0);
        _transfers.Update([Video(400)], T0 + TimeSpan.FromMilliseconds(500));
        var now = T0 + CompareTransfers.SlowAfter;
        _transfers.Update([Video(700)], now);

        Assert.Equal(Video(700), _transfers.Shown("Vidéos/film.mp4", now));
    }

    [Fact]
    public void NoLongerReported_Forgotten_ItsClockRestartsIfItComesBack()
    {
        _transfers.Update([Video(100)], T0);
        _transfers.Update([], T0 + TimeSpan.FromSeconds(2));
        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0 + TimeSpan.FromSeconds(2)));

        _transfers.Update([Video(100)], T0 + TimeSpan.FromSeconds(3));
        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0 + TimeSpan.FromSeconds(3.5)));
    }

    [Fact]
    public void SeveralFiles_EachItsOwnClock()
    {
        var other = new FileProgress("b.iso", 10, 100);
        _transfers.Update([Video(100)], T0);
        _transfers.Update([Video(500), other], T0 + TimeSpan.FromSeconds(0.5));
        var now = T0 + TimeSpan.FromSeconds(1);
        _transfers.Update([Video(900), other], now);

        Assert.Equal(Video(900), _transfers.Shown("Vidéos/film.mp4", now));
        Assert.Null(_transfers.Shown("b.iso", now));
    }

    [Fact]
    public void Clear_ForgetsEverything()
    {
        _transfers.Update([Video(100)], T0);

        _transfers.Clear();

        Assert.Null(_transfers.Shown("Vidéos/film.mp4", T0 + TimeSpan.FromSeconds(5)));
    }

    // ------------------------------------------------------------------ For: what a row shows

    // Tree "Vidéos/a.mp4" (copied to the destination), "Vidéos/b.mov" (copied to the source)
    private static CompareEntry Videos()
    {
        var folder = CompareTree.Build(
        [
            new CompareItem("Vidéos/a.mp4", CompareState.LeftOnly, LeftSize: 1_000, LeftDate: T0),
            new CompareItem("Vidéos/b.mov", CompareState.RightOnly, RightSize: 3_000, RightDate: T0),
        ]).Single();
        folder.Children[0].Action = SyncAction.CopyToRight;
        folder.Children[1].Action = SyncAction.CopyToLeft;
        return folder;
    }

    private void Slow(params FileProgress[] files)
    {
        _transfers.Update(files, T0);
        _transfers.Update(files, T0 + CompareTransfers.SlowAfter);
    }

    private static readonly DateTime Later = T0 + CompareTransfers.SlowAfter;

    [Fact]
    public void For_File_ItsProgressAndAction()
    {
        var folder = Videos();
        Slow(new FileProgress("Vidéos/a.mp4", 250, 1_000));

        Assert.Equal(new CompareTransfer(250, 1_000, SyncAction.CopyToRight, 1), _transfers.For(folder.Children[0], Later));
        Assert.Null(_transfers.For(folder.Children[1], Later));
    }

    [Fact]
    public void For_OpenFolder_Nothing_ItsFilesShowTheirs()
    {
        var folder = Videos();
        Slow(new FileProgress("Vidéos/a.mp4", 250, 1_000));

        Assert.Null(_transfers.For(folder, Later));
    }

    [Fact]
    public void For_FoldedFolder_ItsFileTransfer()
    {
        var folder = Videos();
        folder.IsExpanded = false;
        Slow(new FileProgress("Vidéos/a.mp4", 250, 1_000));

        Assert.Equal(new CompareTransfer(250, 1_000, SyncAction.CopyToRight, 1), _transfers.For(folder, Later));
    }

    [Fact]
    public void For_FoldedFolder_SeveralFiles_AddedUp_ActionOfTheFirst()
    {
        var folder = Videos();
        folder.IsExpanded = false;
        Slow(new FileProgress("Vidéos/b.mov", 1_000, 3_000), new FileProgress("Vidéos/a.mp4", 500, 1_000));

        var transfer = _transfers.For(folder, Later)!;
        Assert.Equal(new CompareTransfer(1_500, 4_000, SyncAction.CopyToRight, 2), transfer);
        Assert.Equal(0.375, transfer.Fraction);
    }

    [Fact]
    public void For_FoldedFolder_QuickTransfersOnly_Nothing()
    {
        var folder = Videos();
        folder.IsExpanded = false;
        _transfers.Update([new FileProgress("Vidéos/a.mp4", 250, 1_000)], T0);

        Assert.Null(_transfers.For(folder, T0));
    }

    [Fact]
    public void For_FoldedFolder_TransferElsewhere_Nothing()
    {
        var folder = Videos();
        folder.IsExpanded = false;
        Slow(new FileProgress("Photos/x.jpg", 250, 1_000));

        Assert.Null(_transfers.For(folder, Later));
    }
}
