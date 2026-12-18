using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareEntryTests
{
    private static CompareEntry File(CompareState state, bool left, bool right) => new()
    {
        Name = "f.txt",
        State = state,
        LeftSize = left ? 10 : null,
        RightSize = right ? 10 : null,
    };

    private static CompareEntry Folder(params CompareEntry[] children)
    {
        var folder = new CompareEntry { Name = "folder", IsFolder = true };
        foreach (var child in children)
        {
            child.Parent = folder;
            folder.Children.Add(child);
        }
        return folder;
    }

    private static CompareEntry WithAction(CompareEntry file, SyncAction action, SyncAction? done = null)
    {
        file.Action = file.DefaultAction = action;
        file.Done = done;
        return file;
    }

    // ------------------------------------------------------------------ MarkDone

    private static readonly DateTime Earlier = new(2026, 11, 1);
    private static readonly DateTime Later = new(2026, 12, 1);

    private static CompareEntry Sides(long? leftSize, DateTime? leftDate, long? rightSize, DateTime? rightDate) => new()
    {
        Name = "f.txt", State = CompareState.LeftNewer, LeftSize = leftSize, LeftDate = leftDate, RightSize = rightSize, RightDate = rightDate,
    };

    [Fact]
    public void MarkDone_CopyToRight_DestinationGetsTheSourceSizeAndDate()
    {
        var file = Sides(100, Later, null, null);

        file.MarkDone(SyncAction.CopyToRight);

        Assert.Equal(SyncAction.CopyToRight, file.Done);
        Assert.Equal((100L, Later), (file.RightSize, file.RightDate));
        Assert.Equal((100L, Later), (file.LeftSize, file.LeftDate));
        Assert.True(file.OnRight);
    }

    [Fact]
    public void MarkDone_CopyToLeft_SourceGetsTheDestinationSizeAndDate()
    {
        var file = Sides(50, Earlier, 80, Later);

        file.MarkDone(SyncAction.CopyToLeft);

        Assert.Equal((80L, Later), (file.LeftSize, file.LeftDate));
    }

    [Theory]
    [InlineData(SyncAction.DeleteRight, true, false)]
    [InlineData(SyncAction.DeleteLeft, false, true)]
    public void MarkDone_Deletion_ThatSideEmptied(SyncAction deletion, bool onLeft, bool onRight)
    {
        var file = Sides(10, Earlier, 10, Earlier);

        file.MarkDone(deletion);

        Assert.Equal((onLeft, onRight), (file.OnLeft, file.OnRight));
    }

    [Fact]
    public void IsDeletedFrom_File_OnlyTheSideDeleted()
    {
        var file = Sides(null, null, 10, Earlier);
        Assert.False(file.IsDeletedFrom(CompareSide.Right));

        file.MarkDone(SyncAction.DeleteRight);

        Assert.True(file.IsDeletedFrom(CompareSide.Right));
        Assert.False(file.IsDeletedFrom(CompareSide.Left));
    }

    [Fact]
    public void IsDeletedFrom_Folder_OnceNothingIsLeftOnThatSide()
    {
        var first = Sides(null, null, 10, Earlier);
        var second = Sides(null, null, 20, Earlier);
        var folder = Folder(first, second);

        first.MarkDone(SyncAction.DeleteRight);
        Assert.False(folder.IsDeletedFrom(CompareSide.Right)); // second still there

        second.MarkDone(SyncAction.DeleteRight);
        Assert.True(folder.IsDeletedFrom(CompareSide.Right));
        Assert.False(folder.IsDeletedFrom(CompareSide.Left));
    }

    [Fact]
    public void IsDeletedFrom_Folder_NothingDeleted_False()
    {
        Assert.False(Folder(File(CompareState.LeftOnly, true, false)).IsDeletedFrom(CompareSide.Right));
    }

    [Fact]
    public void IsDone_File_OnceARunProcessedIt()
    {
        var file = WithAction(File(CompareState.LeftOnly, true, false), SyncAction.CopyToRight);
        Assert.False(file.IsDone);

        file.Done = SyncAction.CopyToRight;

        Assert.True(file.IsDone);
    }

    [Fact]
    public void IsDone_Folder_AllItsDifferentFilesDone_EqualFilesIgnored()
    {
        var folder = Folder(
            WithAction(File(CompareState.LeftOnly, true, false), SyncAction.CopyToRight, done: SyncAction.CopyToRight),
            WithAction(File(CompareState.RightOnly, false, true), SyncAction.DeleteRight, done: SyncAction.DeleteRight),
            WithAction(File(CompareState.Equal, true, true), SyncAction.None));

        Assert.True(folder.IsDone);
    }

    [Fact]
    public void IsDone_Folder_ASkippedFileLeft_NotDone()
    {
        // The run made the other files equal, but the skipped one still differs: the folder is not equal.
        var folder = Folder(
            WithAction(File(CompareState.LeftOnly, true, false), SyncAction.CopyToRight, done: SyncAction.CopyToRight),
            WithAction(File(CompareState.Conflict, true, true), SyncAction.Skip));

        Assert.False(folder.IsDone);
    }

    [Fact]
    public void IsDone_Folder_AFileStillToCopy_NotDone()
    {
        var folder = Folder(
            WithAction(File(CompareState.LeftOnly, true, false), SyncAction.CopyToRight, done: SyncAction.CopyToRight),
            WithAction(File(CompareState.LeftNewer, true, true), SyncAction.CopyToRight));

        Assert.False(folder.IsDone);
    }

    [Fact]
    public void IsDone_Folder_NothingDone_NotDone()
    {
        var folder = Folder(WithAction(File(CompareState.RightOnly, false, true), SyncAction.Skip));

        Assert.False(folder.IsDone);
    }

    [Fact]
    public void Folder_Files_ReturnsAllFilesRecursively_EmptyFoldersToo()
    {
        var a = File(CompareState.LeftOnly, true, false);
        var b = File(CompareState.RightOnly, false, true);
        var c = File(CompareState.Equal, true, true);
        var empty = Folder();
        var root = Folder(a, Folder(b, Folder(c)), empty);

        Assert.Equal([a, b, c, empty], root.Files());
    }

    [Fact]
    public void File_Files_ReturnsItself()
    {
        var f = File(CompareState.Equal, true, true);

        Assert.Equal([f], f.Files());
    }

    [Fact]
    public void Folder_SidePresence_DerivedFromFiles()
    {
        var leftOnly = Folder(File(CompareState.LeftOnly, true, false));
        var mixed = Folder(File(CompareState.LeftOnly, true, false), File(CompareState.RightOnly, false, true));
        var empty = Folder();

        Assert.True(leftOnly.OnLeft);
        Assert.False(leftOnly.OnRight);
        Assert.True(mixed.OnLeft && mixed.OnRight);
        Assert.False(empty.OnLeft || empty.OnRight);
    }

    [Fact]
    public void Depth_CountsParents()
    {
        var f = File(CompareState.Equal, true, true);
        var root = Folder(Folder(f));

        Assert.Equal(0, root.Depth);
        Assert.Equal(1, root.Children[0].Depth);
        Assert.Equal(2, f.Depth);
    }

    [Fact]
    public void IsOverridden_TrueOnlyForFileWithChangedAction()
    {
        var f = File(CompareState.LeftOnly, true, false);
        f.DefaultAction = f.Action = SyncAction.CopyToRight;
        Assert.False(f.IsOverridden);

        f.Action = SyncAction.Skip;
        Assert.True(f.IsOverridden);

        var folder = Folder(f);
        folder.Action = SyncAction.Skip;
        Assert.False(folder.IsOverridden);
    }

    [Theory]
    [InlineData(CompareState.LeftOnly, true, false, ActionDirection.ToRight, SyncAction.CopyToRight)]
    [InlineData(CompareState.LeftOnly, true, false, ActionDirection.ToLeft, SyncAction.DeleteLeft)]
    [InlineData(CompareState.RightOnly, false, true, ActionDirection.ToRight, SyncAction.DeleteRight)]
    [InlineData(CompareState.RightOnly, false, true, ActionDirection.ToLeft, SyncAction.CopyToLeft)]
    [InlineData(CompareState.Conflict, true, true, ActionDirection.ToLeft, SyncAction.CopyToLeft)]
    [InlineData(CompareState.LeftNewer, true, true, ActionDirection.Skip, SyncAction.Skip)]
    [InlineData(CompareState.Equal, true, true, ActionDirection.Skip, SyncAction.None)]
    [InlineData(CompareState.Equal, true, true, ActionDirection.ToRight, SyncAction.None)]
    public void ActionFor_EachButton(CompareState state, bool left, bool right, ActionDirection direction, SyncAction expected)
    {
        Assert.Equal(expected, File(state, left, right).ActionFor(direction));
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight, true)]
    [InlineData(SyncAction.DeleteLeft, true)]
    [InlineData(SyncAction.Skip, true)]
    [InlineData(SyncAction.CopyToLeft, false)]   // nothing on the right to copy
    [InlineData(SyncAction.DeleteRight, false)]
    [InlineData(SyncAction.None, false)]
    public void Allows_DependsOnTheSidesTheFileIsOn(SyncAction action, bool expected)
    {
        Assert.Equal(expected, File(CompareState.LeftOnly, true, false).Allows(action));
    }

    [Fact]
    public void ActionFor_AlwaysAllowed()
    {
        foreach (var state in Enum.GetValues<CompareState>())
            foreach (var (left, right) in new[] { (true, false), (false, true), (true, true) })
            {
                if (state == CompareState.LeftOnly && !left || state == CompareState.RightOnly && !right) continue;
                var f = File(state, left, right);
                foreach (var direction in Enum.GetValues<ActionDirection>())
                    Assert.True(f.Allows(f.ActionFor(direction)));
            }
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight, ActionDirection.ToRight)]
    [InlineData(SyncAction.DeleteRight, ActionDirection.ToRight)]
    [InlineData(SyncAction.CopyToLeft, ActionDirection.ToLeft)]
    [InlineData(SyncAction.DeleteLeft, ActionDirection.ToLeft)]
    [InlineData(SyncAction.Skip, ActionDirection.Skip)]
    [InlineData(SyncAction.None, ActionDirection.Skip)]
    public void Direction_MatchesCurrentAction(SyncAction action, ActionDirection expected)
    {
        var f = File(CompareState.LeftNewer, true, true);
        f.Action = action;

        Assert.Equal(expected, f.Direction);
    }

    [Fact]
    public void FolderDirection_SharedByChangedFiles_IgnoresEqualFiles()
    {
        var a = File(CompareState.LeftOnly, true, false);
        var b = File(CompareState.RightOnly, false, true);
        var same = File(CompareState.Equal, true, true);
        a.Action = SyncAction.CopyToRight;
        b.Action = SyncAction.DeleteRight;
        same.Action = SyncAction.None;
        var folder = Folder(a, b, same);

        Assert.Equal(ActionDirection.ToRight, folder.FolderDirection);

        b.Action = SyncAction.CopyToLeft;
        Assert.Null(folder.FolderDirection);   // mixed
    }

    [Fact]
    public void FolderDirection_FilesDoneByARunIgnored()
    {
        // Copied by the run (equal now) and a skipped conflict: the folder's direction is the conflict's.
        var folder = Folder(
            WithAction(File(CompareState.LeftOnly, true, false), SyncAction.CopyToRight, done: SyncAction.CopyToRight),
            WithAction(File(CompareState.Conflict, true, true), SyncAction.Skip));

        Assert.Equal(ActionDirection.Skip, folder.FolderDirection);
    }

    [Fact]
    public void FolderDirection_NoChangedFile_Null()
    {
        Assert.Null(Folder(File(CompareState.Equal, true, true)).FolderDirection);
        Assert.Null(Folder().FolderDirection);
    }

    [Fact]
    public void RelativePath_JoinsFolderNamesWithSlash()
    {
        var file = File(CompareState.Equal, true, true);
        var inner = Folder(file);
        inner.Name = "2026";
        var outer = Folder(inner);
        outer.Name = "Factures";

        Assert.Equal("Factures/2026/f.txt", file.RelativePath);
        Assert.Equal("Factures/2026", inner.RelativePath);
        Assert.Equal("Factures", outer.RelativePath);
    }

    // ------------------------------------------------------------------ Folder presence

    [Fact]
    public void FolderPresence_FromItsFiles_WhenNotListed()
    {
        var folder = Folder(File(CompareState.LeftOnly, left: true, right: false));

        Assert.Equal((true, false), (folder.OnLeft, folder.OnRight));
    }

    [Fact]
    public void FolderPresence_Listed_EvenEmpty()
    {
        var folder = Folder();
        folder.ListedOnRight = true;

        Assert.Equal((false, true), (folder.OnLeft, folder.OnRight));
    }

    [Fact]
    public void FolderPresence_ListedThere_ItsFilesOnTheOtherSideOnly_OnBoth()
    {
        var folder = Folder(File(CompareState.LeftOnly, left: true, right: false));
        folder.ListedOnRight = true;

        Assert.Equal((true, true), (folder.OnLeft, folder.OnRight));
    }

    [Fact]
    public void FolderPresence_ASubfolderThere_ParentThereToo()
    {
        var sub = Folder();
        sub.ListedOnLeft = true;
        var parent = Folder(sub);

        Assert.True(parent.OnLeft);
        Assert.False(parent.OnRight);
    }

    [Fact]
    public void FolderPresence_ARunDeletedItsFilesThere_NoLongerThere()
    {
        // The run removes the folders its deletions empty
        var file = WithAction(File(CompareState.RightOnly, left: false, right: true), SyncAction.DeleteRight);
        var folder = Folder(file);
        folder.ListedOnRight = true;

        file.MarkDone(SyncAction.DeleteRight);

        Assert.False(folder.OnRight);
        Assert.True(folder.IsDeletedFrom(CompareSide.Right));
    }

    // ------------------------------------------------------------------ Empty folders

    private static CompareEntry EmptyFolder(bool left, bool right, SyncAction action = SyncAction.None)
    {
        var folder = new CompareEntry
        {
            Name = "vide", IsFolder = true, ListedOnLeft = left, ListedOnRight = right,
            State = left && right ? CompareState.Equal : left ? CompareState.LeftOnly : CompareState.RightOnly,
        };
        folder.Action = folder.DefaultAction = action;
        return folder;
    }

    [Fact]
    public void IsLeaf_FilesAndEmptyFolders()
    {
        var file = File(CompareState.Equal, true, true);

        Assert.True(file.IsLeaf);
        Assert.True(EmptyFolder(true, false).IsLeaf);
        Assert.False(Folder(file).IsLeaf);
    }

    [Fact]
    public void PlanPath_FolderEndsWithSlash()
    {
        var file = File(CompareState.Equal, true, true);
        var folder = Folder(file);

        Assert.Equal(("folder/", "folder/f.txt"), (folder.PlanPath, file.PlanPath));
    }

    [Fact]
    public void EmptyFolder_ChangedAction_Overridden()
    {
        var folder = EmptyFolder(true, false, SyncAction.CopyToRight);
        folder.Action = SyncAction.Skip;

        Assert.True(folder.IsOverridden);
    }

    [Fact]
    public void EmptyFolder_ActionsLikeAFile()
    {
        var folder = EmptyFolder(false, true, SyncAction.DeleteRight);

        Assert.Equal(SyncAction.CopyToLeft, folder.ActionFor(ActionDirection.ToLeft));
        Assert.Equal(SyncAction.DeleteRight, folder.ActionFor(ActionDirection.ToRight));
        Assert.Equal(ActionDirection.ToRight, folder.FolderDirection);
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight)]
    [InlineData(SyncAction.CopyToLeft)]
    public void EmptyFolder_Created_OnBothSides_Done(SyncAction action)
    {
        var folder = EmptyFolder(action == SyncAction.CopyToRight, action == SyncAction.CopyToLeft, action);

        folder.MarkDone(action);

        Assert.Equal((true, true), (folder.OnLeft, folder.OnRight));
        Assert.True(folder.IsDone);
        Assert.Equal(action, folder.Done);
    }

    [Fact]
    public void EmptyFolder_Removed_NoLongerThere_StruckThrough()
    {
        var folder = EmptyFolder(false, true, SyncAction.DeleteRight);

        folder.MarkDone(SyncAction.DeleteRight);

        Assert.Equal((false, false), (folder.OnLeft, folder.OnRight));
        Assert.True(folder.IsDeletedFrom(CompareSide.Right));
        Assert.True(folder.IsDone);
    }

    [Fact]
    public void EmptyFolder_RemovedFromOneSide_KeptOnTheOther()
    {
        var folder = EmptyFolder(true, true, SyncAction.DeleteLeft);

        folder.MarkDone(SyncAction.DeleteLeft);

        Assert.Equal((false, true), (folder.OnLeft, folder.OnRight));
    }
}
