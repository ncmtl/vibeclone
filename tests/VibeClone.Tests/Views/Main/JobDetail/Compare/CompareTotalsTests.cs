using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareTotalsTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0);

    private static CompareEntry File(CompareState state, long? left, long? right, SyncAction action = SyncAction.None,
        double? leftAge = null, double? rightAge = null) => new()
    {
        Name = "f.txt", State = state, Action = action,
        LeftSize = left, RightSize = right,
        LeftDate = left is null ? null : Day.AddDays(-(leftAge ?? 0)),
        RightDate = right is null ? null : Day.AddDays(-(rightAge ?? 0)),
    };

    private static CompareEntry Folder(params CompareEntry[] children)
    {
        var folder = new CompareEntry { Name = "dir", IsFolder = true };
        foreach (var child in children)
        {
            child.Parent = folder;
            folder.Children.Add(child);
        }
        return folder;
    }

    [Fact]
    public void Size_FolderTotalOnEachSide_SubfoldersIncluded()
    {
        var folder = Folder(
            File(CompareState.Equal, 100, 100),
            File(CompareState.LeftOnly, 50, null),
            Folder(File(CompareState.RightOnly, null, 7)));

        Assert.Equal(150, CompareTotals.Size(folder, CompareSide.Left));
        Assert.Equal(107, CompareTotals.Size(folder, CompareSide.Right));
    }

    [Fact]
    public void Size_NothingOnThatSide_Null()
    {
        var folder = Folder(File(CompareState.LeftOnly, 50, null));

        Assert.Null(CompareTotals.Size(folder, CompareSide.Right));
        Assert.Null(CompareTotals.Size(Folder(), CompareSide.Left));
    }

    [Fact]
    public void Size_File_ItsOwn()
    {
        Assert.Equal(42, CompareTotals.Size(File(CompareState.LeftNewer, 42, 40), CompareSide.Left));
    }

    [Fact]
    public void Date_MostRecentOnThatSide()
    {
        var folder = Folder(
            File(CompareState.LeftNewer, 1, 1, leftAge: 1, rightAge: 30),
            File(CompareState.RightNewer, 1, 1, leftAge: 20, rightAge: 3));

        Assert.Equal(Day.AddDays(-1), CompareTotals.Date(folder, CompareSide.Left));
        Assert.Equal(Day.AddDays(-3), CompareTotals.Date(folder, CompareSide.Right));
        Assert.Null(CompareTotals.Date(Folder(File(CompareState.LeftOnly, 1, null)), CompareSide.Right));
    }

    [Fact]
    public void Changes_FilesThatDiffer()
    {
        var folder = Folder(
            File(CompareState.Equal, 1, 1),
            File(CompareState.LeftOnly, 1, null),
            Folder(File(CompareState.Conflict, 1, 1), File(CompareState.Equal, 1, 1)));

        Assert.Equal(2, CompareTotals.Changes(folder));
        Assert.Equal(0, CompareTotals.Changes(Folder(File(CompareState.Equal, 1, 1))));
    }

    [Fact]
    public void TransferSize_CopiesBothWays_FromTheSideCopied()
    {
        var folder = Folder(
            File(CompareState.LeftNewer, 100, 90, SyncAction.CopyToRight),
            File(CompareState.RightNewer, 10, 20, SyncAction.CopyToLeft),
            File(CompareState.RightOnly, null, 5000, SyncAction.DeleteRight),
            File(CompareState.Conflict, 300, 300, SyncAction.Skip));

        Assert.Equal(120, CompareTotals.TransferSize(folder));
    }

    private static CompareEntry Done(CompareEntry file)
    {
        file.Done = file.Action;
        return file;
    }

    [Fact]
    public void Changes_FilesDoneByARun_NoLongerCounted()
    {
        var folder = Folder(
            Done(File(CompareState.LeftOnly, 1, null, SyncAction.CopyToRight)),
            File(CompareState.Conflict, 1, 1, SyncAction.Skip));

        Assert.Equal(1, CompareTotals.Changes(folder));
        Assert.Equal(0, CompareTotals.Changes(Folder(Done(File(CompareState.LeftOnly, 1, null, SyncAction.CopyToRight)))));
    }

    [Fact]
    public void TransferSize_FilesDoneByARun_NoLongerCounted()
    {
        var folder = Folder(
            Done(File(CompareState.LeftNewer, 100, 90, SyncAction.CopyToRight)),
            File(CompareState.RightNewer, 10, 20, SyncAction.CopyToLeft));

        Assert.Equal(20, CompareTotals.TransferSize(folder));
    }

    [Fact]
    public void Counters_EachAction_AndSizeToTransfer()
    {
        var roots = new[]
        {
            Folder(
                File(CompareState.LeftOnly, 100, null, SyncAction.CopyToRight),
                File(CompareState.LeftNewer, 50, 40, SyncAction.CopyToRight),
                File(CompareState.RightNewer, 10, 20, SyncAction.CopyToLeft)),
            File(CompareState.RightOnly, null, 5000, SyncAction.DeleteRight),
            File(CompareState.LeftOnly, 7, null, SyncAction.DeleteLeft),
            File(CompareState.Conflict, 300, 300, SyncAction.Skip),
            File(CompareState.Equal, 1, 1),
        };

        Assert.Equal(new CompareCounters(ToRight: 2, ToLeft: 1, Delete: 2, Skip: 1, TransferSize: 170), CompareTotals.Counters(roots));
    }

    [Fact]
    public void Counters_FilesDoneByARun_NoLongerCounted()
    {
        var roots = new[]
        {
            Done(File(CompareState.LeftOnly, 100, null, SyncAction.CopyToRight)),
            File(CompareState.LeftNewer, 50, 40, SyncAction.CopyToRight),
            Done(File(CompareState.RightOnly, null, 5000, SyncAction.DeleteRight)),
            Done(File(CompareState.RightNewer, 10, 20, SyncAction.CopyToLeft)),
        };

        Assert.Equal(new CompareCounters(ToRight: 1, ToLeft: 0, Delete: 0, Skip: 0, TransferSize: 50), CompareTotals.Counters(roots));
    }

    [Fact]
    public void Counters_NothingShown_Zero()
    {
        Assert.Equal(new CompareCounters(0, 0, 0, 0, 0), CompareTotals.Counters([]));
    }

    [Fact]
    public void ChangesTip_CountAndSizeToTransfer()
    {
        var folder = Folder(
            File(CompareState.LeftOnly, 248_000, null, SyncAction.CopyToRight),
            File(CompareState.LeftOnly, 251_000, null, SyncAction.CopyToRight));

        Assert.Equal("2 fichiers différents · 499 Ko à transférer", CompareTotals.ChangesTip(folder));
    }

    [Fact]
    public void ChangesTip_OneFile_NothingToTransfer()
    {
        var folder = Folder(File(CompareState.Conflict, 1, 1, SyncAction.Skip));

        Assert.Equal("1 fichier différent · rien à transférer", CompareTotals.ChangesTip(folder));
    }
}
