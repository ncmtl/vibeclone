using VibeClone.Rclone;

namespace VibeClone.Rclone.Tests;

public class SyncActionsTests
{
    private static readonly DateTime Left = new(2026, 12, 1);
    private static readonly DateTime Right = new(2026, 11, 1);

    private static readonly CompareItem New = new("a/new.txt", CompareState.LeftOnly, LeftSize: 100, LeftDate: Left);
    private static readonly CompareItem Edited = new("a/edited.txt", CompareState.LeftNewer, 200, Left, 150, Right);
    private static readonly CompareItem Extra = new("old.txt", CompareState.RightOnly, RightSize: 300, RightDate: Right);
    private static readonly CompareItem Same = new("same.txt", CompareState.Equal, 50, Right, 50, Right);

    [Theory]
    [InlineData(CompareState.Equal, SyncMode.Copy, SyncAction.None)]
    [InlineData(CompareState.Equal, SyncMode.Bisync, SyncAction.None)]
    [InlineData(CompareState.LeftOnly, SyncMode.Copy, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftOnly, SyncMode.Sync, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftOnly, SyncMode.Bisync, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftNewer, SyncMode.Sync, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightOnly, SyncMode.Copy, SyncAction.Skip)]
    [InlineData(CompareState.RightOnly, SyncMode.Sync, SyncAction.DeleteRight)]
    [InlineData(CompareState.RightOnly, SyncMode.Bisync, SyncAction.CopyToLeft)]
    [InlineData(CompareState.RightNewer, SyncMode.Copy, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightNewer, SyncMode.Sync, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightNewer, SyncMode.Bisync, SyncAction.CopyToLeft)]
    [InlineData(CompareState.Conflict, SyncMode.Sync, SyncAction.CopyToRight)]
    [InlineData(CompareState.Conflict, SyncMode.Bisync, SyncAction.Skip)]
    public void Default_DependsOnStateAndMode(CompareState state, SyncMode mode, SyncAction expected)
    {
        Assert.Equal(expected, SyncActions.Default(state, mode));
    }

    [Theory]
    [InlineData(CompareState.LeftOnly, ChangedSides.Left, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftOnly, ChangedSides.Right, SyncAction.DeleteLeft)]
    [InlineData(CompareState.RightOnly, ChangedSides.Right, SyncAction.CopyToLeft)]
    [InlineData(CompareState.RightOnly, ChangedSides.Left, SyncAction.DeleteRight)]
    [InlineData(CompareState.RightNewer, ChangedSides.Left, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftNewer, ChangedSides.Right, SyncAction.CopyToLeft)]
    [InlineData(CompareState.Conflict, ChangedSides.Both, SyncAction.Skip)]
    [InlineData(CompareState.LeftOnly, ChangedSides.Both, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightOnly, ChangedSides.Both, SyncAction.CopyToLeft)]
    [InlineData(CompareState.Equal, ChangedSides.Both, SyncAction.None)]
    [InlineData(CompareState.RightOnly, ChangedSides.None, SyncAction.Skip)]
    [InlineData(CompareState.LeftNewer, ChangedSides.None, SyncAction.Skip)]
    public void Default_Bisync_WhatChangedSinceTheLastRunDecides(CompareState state, ChangedSides changed, SyncAction expected)
    {
        Assert.Equal(expected, SyncActions.Default(state, SyncMode.Bisync, changed));
        Assert.Equal(expected, SyncActions.Default(new CompareItem("f.txt", state) { Changed = changed }, SyncMode.Bisync));
    }

    [Theory]
    [InlineData(SyncMode.Sync)]
    [InlineData(SyncMode.Copy)]
    public void Default_OtherModes_HistoryIgnored(SyncMode mode)
    {
        Assert.Equal(SyncActions.Default(CompareState.LeftOnly, mode), SyncActions.Default(CompareState.LeftOnly, mode, ChangedSides.Right));
    }

    [Fact]
    public void Default_Bisync_NoHistory_TheDates()
    {
        Assert.Equal(SyncAction.CopyToLeft, SyncActions.Default(CompareState.RightOnly, SyncMode.Bisync, null));
    }

    [Fact]
    public void Plan_Bisync_DeletionsFromTheHistory()
    {
        CompareItem[] items = [Extra with { Changed = ChangedSides.Left }, New with { Changed = ChangedSides.Right }];

        Assert.Equal([new FileTransfer("old.txt", SyncAction.DeleteRight), new FileTransfer("a/new.txt", SyncAction.DeleteLeft),
            FileTransfer.Folder("a", SyncAction.DeleteLeft)],
            SyncActions.Plan(items, SyncMode.Bisync));
    }

    // ------------------------------------------------------------------ Allowed / Mirror

    [Fact]
    public void Allowed_EqualFile_NoAction()
    {
        Assert.Equal([SyncAction.None], SyncActions.Allowed(CompareState.Equal, true, true));
    }

    [Fact]
    public void Allowed_LeftOnlyFile()
    {
        Assert.Equal([SyncAction.CopyToRight, SyncAction.DeleteLeft, SyncAction.Skip], SyncActions.Allowed(CompareState.LeftOnly, true, false));
    }

    [Fact]
    public void Allowed_RightOnlyFile()
    {
        Assert.Equal([SyncAction.CopyToLeft, SyncAction.DeleteRight, SyncAction.Skip], SyncActions.Allowed(CompareState.RightOnly, false, true));
    }

    [Fact]
    public void Allowed_FileOnBothSides_NoDelete()
    {
        Assert.Equal([SyncAction.CopyToRight, SyncAction.CopyToLeft, SyncAction.Skip], SyncActions.Allowed(CompareState.Conflict, true, true));
    }

    [Theory]
    [InlineData(CompareState.Equal, true, true, true, SyncAction.None)]
    [InlineData(CompareState.LeftOnly, true, false, true, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightOnly, false, true, true, SyncAction.DeleteRight)]
    [InlineData(CompareState.RightOnly, false, true, false, SyncAction.CopyToLeft)]
    [InlineData(CompareState.LeftOnly, true, false, false, SyncAction.DeleteLeft)]
    [InlineData(CompareState.Conflict, true, true, true, SyncAction.CopyToRight)]
    [InlineData(CompareState.Conflict, true, true, false, SyncAction.CopyToLeft)]
    public void Mirror_MakesOneSideMatchTheOther(CompareState state, bool left, bool right, bool toRight, SyncAction expected)
    {
        Assert.Equal(expected, SyncActions.Mirror(state, left, right, toRight));
    }

    [Fact]
    public void Mirror_AlwaysAllowed()
    {
        foreach (var state in Enum.GetValues<CompareState>())
            foreach (var (left, right) in new[] { (true, false), (false, true), (true, true) })
                foreach (var toRight in new[] { true, false })
                    Assert.Contains(SyncActions.Mirror(state, left, right, toRight), SyncActions.Allowed(state, left, right));
    }

    [Theory]
    [InlineData(SyncAction.None, false)]
    [InlineData(SyncAction.Skip, false)]
    [InlineData(SyncAction.CopyToRight, true)]
    [InlineData(SyncAction.CopyToLeft, true)]
    [InlineData(SyncAction.DeleteLeft, true)]
    [InlineData(SyncAction.DeleteRight, true)]
    public void Changes_OnlyCopiesAndDeletions(SyncAction action, bool expected)
    {
        Assert.Equal(expected, SyncActions.Changes(action));
    }

    [Fact]
    public void Plan_Sync_InTheComparisonOrder_DeletionsIncluded_EqualFilesLeftOut()
    {
        var plan = SyncActions.Plan([Extra, New, Same, Edited], SyncMode.Sync);

        Assert.Equal(
        [
            new FileTransfer("old.txt", SyncAction.DeleteRight),
            new FileTransfer("a/new.txt", SyncAction.CopyToRight),
            new FileTransfer("a/edited.txt", SyncAction.CopyToRight),
        ], plan);
    }

    [Fact]
    public void Plan_Copy_SkippedFilesLeftOut()
    {
        var plan = SyncActions.Plan([Extra, New], SyncMode.Copy);

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight)], plan);
    }

    [Fact]
    public void Plan_NothingToDo_Empty()
    {
        Assert.Empty(SyncActions.Plan([Same], SyncMode.Sync));
        Assert.Empty(SyncActions.Plan([], SyncMode.Bisync));
    }

    [Fact]
    public void ToProcess_GivenOrder_DeletionsMixedWithCopies_NothingToDoLeftOut()
    {
        var files = SyncActions.ToProcess(
        [
            new FileTransfer("d1", SyncAction.DeleteLeft),
            new FileTransfer("c1", SyncAction.CopyToLeft),
            new FileTransfer("s", SyncAction.Skip),
            new FileTransfer("d2", SyncAction.DeleteRight),
            new FileTransfer("n", SyncAction.None),
            new FileTransfer("c2", SyncAction.CopyToRight),
        ]);

        Assert.Equal(["d1", "c1", "d2", "c2"], files.Select(t => t.Path));
    }

    [Fact]
    public void Bytes_SizeOfTheCopiedSide()
    {
        Assert.Equal(200, SyncActions.Bytes(Edited, SyncAction.CopyToRight));
        Assert.Equal(150, SyncActions.Bytes(Edited, SyncAction.CopyToLeft));
        Assert.Equal(0, SyncActions.Bytes(Extra, SyncAction.DeleteRight));
        Assert.Equal(0, SyncActions.Bytes(Edited, SyncAction.Skip));
    }

    [Fact]
    public void After_CopyToRight_SameOnBothSides()
    {
        Assert.Equal(new CompareItem("a/edited.txt", CompareState.Equal, 200, Left, 200, Left), SyncActions.After(Edited, SyncAction.CopyToRight));
        Assert.Equal(new CompareItem("a/new.txt", CompareState.Equal, 100, Left, 100, Left), SyncActions.After(New, SyncAction.CopyToRight));
    }

    [Fact]
    public void After_CopyToLeft_SameOnBothSides()
    {
        Assert.Equal(new CompareItem("old.txt", CompareState.Equal, 300, Right, 300, Right), SyncActions.After(Extra, SyncAction.CopyToLeft));
    }

    [Fact]
    public void After_DeletingTheOnlyCopy_FileGone()
    {
        Assert.Null(SyncActions.After(Extra, SyncAction.DeleteRight));
        Assert.Null(SyncActions.After(New, SyncAction.DeleteLeft));
    }

    [Fact]
    public void After_DeletingOneSide_FileLeftOnTheOther()
    {
        Assert.Equal(new CompareItem("a/edited.txt", CompareState.LeftOnly, LeftSize: 200, LeftDate: Left), SyncActions.After(Edited, SyncAction.DeleteRight));
        Assert.Equal(new CompareItem("a/edited.txt", CompareState.RightOnly, RightSize: 150, RightDate: Right), SyncActions.After(Edited, SyncAction.DeleteLeft));
    }

    [Theory]
    [InlineData(SyncAction.Skip)]
    [InlineData(SyncAction.None)]
    public void After_NoChange_SameFile(SyncAction action)
    {
        Assert.Equal(Edited, SyncActions.After(Edited, action));
    }

    [Fact]
    public void After_CopyFromAMissingSide_Unchanged()
    {
        Assert.Equal(New, SyncActions.After(New, SyncAction.CopyToLeft));
    }

    [Fact]
    public void LogMessage_LikeRclone()
    {
        Assert.Equal("Copied (new)", SyncActions.LogMessage(New, SyncAction.CopyToRight));
        Assert.Equal("Copied (replaced existing)", SyncActions.LogMessage(Edited, SyncAction.CopyToRight));
        Assert.Equal("Copied (new)", SyncActions.LogMessage(Extra, SyncAction.CopyToLeft));
        Assert.Equal("Copied (replaced existing)", SyncActions.LogMessage(Edited, SyncAction.CopyToLeft));
        Assert.Equal("Deleted", SyncActions.LogMessage(Extra, SyncAction.DeleteRight));
    }

    // ------------------------------------------------------------------ Emptied folders

    private static (string Path, bool OnLeft, bool OnRight, SyncAction Action) OnRightOnly(string path, SyncAction action) => (path, false, true, action);
    private static (string Path, bool OnLeft, bool OnRight, SyncAction Action) OnBoth(string path, SyncAction action = SyncAction.None) => (path, true, true, action);
    private static (string Path, bool OnLeft, bool OnRight, SyncAction Action) OnLeftOnly(string path, SyncAction action) => (path, true, false, action);

    [Fact]
    public void FileTransferFolder_EndsWithSlash()
    {
        Assert.Equal(new FileTransfer("a/b/", SyncAction.DeleteRight), FileTransfer.Folder("a/b", SyncAction.DeleteRight));
        Assert.Equal(new FileTransfer("a/b/", SyncAction.DeleteRight), FileTransfer.Folder("a/b/", SyncAction.DeleteRight));
        Assert.True(FileTransfer.Folder("a", SyncAction.DeleteLeft).IsFolder);
        Assert.False(new FileTransfer("a/b.txt", SyncAction.DeleteLeft).IsFolder);
    }

    [Fact]
    public void EmptiedFolders_EveryFileDeleted_HighestFolderOnly()
    {
        var folders = SyncActions.EmptiedFolders([
            OnRightOnly("ok/film.mp4", SyncAction.DeleteRight),
            OnRightOnly("ok/sub/deeper/note.txt", SyncAction.DeleteRight),
        ]);

        Assert.Equal([FileTransfer.Folder("ok", SyncAction.DeleteRight)], folders);
    }

    [Fact]
    public void EmptiedFolders_AFileKeptThere_FolderKept_ItsEmptiedSubfolderListed()
    {
        var folders = SyncActions.EmptiedFolders([
            OnBoth("photos/a.jpg"),
            OnRightOnly("photos/2020/b.jpg", SyncAction.DeleteRight),
        ]);

        Assert.Equal([FileTransfer.Folder("photos/2020", SyncAction.DeleteRight)], folders);
    }

    [Theory]
    [InlineData(SyncAction.Skip)]
    [InlineData(SyncAction.CopyToLeft)]
    public void EmptiedFolders_AFileLeftOnThatSide_NotListed(SyncAction action)
    {
        var folders = SyncActions.EmptiedFolders([
            OnRightOnly("docs/old.txt", SyncAction.DeleteRight),
            OnRightOnly("docs/other.txt", action),
        ]);

        Assert.Empty(folders);
    }

    [Fact]
    public void EmptiedFolders_AFileCopiedThere_NotListed()
    {
        var folders = SyncActions.EmptiedFolders([
            OnRightOnly("docs/old.txt", SyncAction.DeleteRight),
            OnLeftOnly("docs/new.txt", SyncAction.CopyToRight),
        ]);

        Assert.Empty(folders);
    }

    [Fact]
    public void EmptiedFolders_FilesAtTheRoot_None()
    {
        Assert.Empty(SyncActions.EmptiedFolders([OnRightOnly("old.txt", SyncAction.DeleteRight)]));
    }

    [Fact]
    public void EmptiedFolders_BothSides_RightFirst_SortedOnEachSide()
    {
        var folders = SyncActions.EmptiedFolders([
            OnRightOnly("z/x.txt", SyncAction.DeleteRight),
            OnLeftOnly("l/y.txt", SyncAction.DeleteLeft),
            OnRightOnly("b/x.txt", SyncAction.DeleteRight),
        ]);

        Assert.Equal(
            [FileTransfer.Folder("b", SyncAction.DeleteRight), FileTransfer.Folder("z", SyncAction.DeleteRight), FileTransfer.Folder("l", SyncAction.DeleteLeft)],
            folders);
    }

    [Fact]
    public void EmptiedFolders_SameNameStart_NotTakenForASubfolder()
    {
        // "photos" is not the parent of "photos 2020": "photos 2020" is emptied, "photos" keeps its file
        var folders = SyncActions.EmptiedFolders([
            OnBoth("photos/a.jpg"),
            OnRightOnly("photos 2020/b.jpg", SyncAction.DeleteRight),
        ]);

        Assert.Equal([FileTransfer.Folder("photos 2020", SyncAction.DeleteRight)], folders);
    }

    [Fact]
    public void Plan_Sync_EmptiedFoldersAfterTheFiles()
    {
        CompareItem[] items = [new("old/x.txt", CompareState.RightOnly, RightSize: 1, RightDate: Right), New];

        Assert.Equal(
            [new FileTransfer("old/x.txt", SyncAction.DeleteRight), new FileTransfer("a/new.txt", SyncAction.CopyToRight), FileTransfer.Folder("old", SyncAction.DeleteRight)],
            SyncActions.Plan(items, SyncMode.Sync));
    }

    [Fact]
    public void Plan_FoldersHoldingFiles_NoActionOfTheirOwn()
    {
        CompareItem[] items = [CompareItem.Folder("a", onLeft: true, onRight: false), New];

        Assert.Equal([new FileTransfer("a/new.txt", SyncAction.CopyToRight)], SyncActions.Plan(items, SyncMode.Sync));
    }

    // ------------------------------------------------------------------ Empty folders

    private static readonly CompareItem EmptyOnLeft = CompareItem.Folder("vide", onLeft: true, onRight: false);
    private static readonly CompareItem EmptyOnRight = CompareItem.Folder("ancien/vide", onLeft: false, onRight: true);

    [Fact]
    public void EmptyFolders_OnlyThoseHoldingNothing()
    {
        CompareItem[] items = [CompareItem.Folder("a", true, false), New, CompareItem.Folder("a/sous", true, true), EmptyOnLeft];

        Assert.Equal(["a/sous/", "vide/"], SyncActions.EmptyFolders(items).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EmptyFolders_HoldingAnEmptyFolder_NotEmpty()
    {
        CompareItem[] items = [CompareItem.Folder("ancien", false, true), EmptyOnRight];

        Assert.Equal(["ancien/vide/"], SyncActions.EmptyFolders(items));
    }

    [Fact]
    public void EmptyFolders_SameNameStart_NotTakenForAParent()
    {
        CompareItem[] items = [CompareItem.Folder("a", true, true), new("ab/x.txt", CompareState.Equal, 1, Left, 1, Left)];

        Assert.Equal(["a/"], SyncActions.EmptyFolders(items));
    }

    [Fact]
    public void Plan_Copy_EmptyFolderCreated_DestinationOnlyOneKept()
    {
        Assert.Equal([FileTransfer.Folder("vide", SyncAction.CopyToRight)],
            SyncActions.Plan([EmptyOnLeft, EmptyOnRight, CompareItem.Folder("ancien", false, true)], SyncMode.Copy));
    }

    [Fact]
    public void Plan_Sync_EmptyFolderCreated_DestinationOnlyOneRemovedWithItsEmptiedParent()
    {
        var plan = SyncActions.Plan([CompareItem.Folder("ancien", false, true), EmptyOnRight, EmptyOnLeft], SyncMode.Sync);

        Assert.Equal([FileTransfer.Folder("ancien/vide", SyncAction.DeleteRight), FileTransfer.Folder("vide", SyncAction.CopyToRight),
            FileTransfer.Folder("ancien", SyncAction.DeleteRight)], plan);
    }

    [Fact]
    public void Plan_Bisync_DestinationOnlyEmptyFolderCreatedInTheSource()
    {
        Assert.Equal([FileTransfer.Folder("ancien/vide", SyncAction.CopyToLeft)], SyncActions.Plan([EmptyOnRight], SyncMode.Bisync));
    }

    [Fact]
    public void Plan_EmptyFolderOnBothSides_Nothing()
    {
        Assert.Empty(SyncActions.Plan([CompareItem.Folder("vide", true, true)], SyncMode.Sync));
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight)]
    [InlineData(SyncAction.CopyToLeft)]
    public void After_FolderCopied_OnBothSides(SyncAction action)
    {
        Assert.Equal(CompareItem.Folder("vide", true, true), SyncActions.After(EmptyOnLeft, action));
    }

    [Fact]
    public void After_FolderDeletedFromItsOnlySide_Gone()
    {
        Assert.Null(SyncActions.After(EmptyOnRight, SyncAction.DeleteRight));
        Assert.Null(SyncActions.After(EmptyOnLeft, SyncAction.DeleteLeft));
    }

    [Fact]
    public void After_FolderDeletedFromOneSide_LeftOnTheOther()
    {
        var both = CompareItem.Folder("vide", true, true);

        Assert.Equal(CompareItem.Folder("vide", true, false), SyncActions.After(both, SyncAction.DeleteRight));
        Assert.Equal(CompareItem.Folder("vide", false, true), SyncActions.After(both, SyncAction.DeleteLeft));
    }

    [Theory]
    [InlineData(SyncAction.Skip)]
    [InlineData(SyncAction.None)]
    public void After_FolderNotChanged_Same(SyncAction action)
    {
        Assert.Equal(EmptyOnLeft, SyncActions.After(EmptyOnLeft, action));
    }

    [Fact]
    public void LogMessage_Folder_LikeRclone()
    {
        Assert.Equal("Made directory", SyncActions.LogMessage(EmptyOnLeft, SyncAction.CopyToRight));
        Assert.Equal("Removing directory", SyncActions.LogMessage(EmptyOnRight, SyncAction.DeleteRight));
    }

    [Fact]
    public void Bytes_Folder_None()
    {
        Assert.Equal(0, SyncActions.Bytes(EmptyOnLeft, SyncAction.CopyToRight));
    }
}
