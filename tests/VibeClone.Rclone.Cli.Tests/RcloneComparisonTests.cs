using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

public class RcloneComparisonTests
{
    private static readonly DateTimeOffset Date = new(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(1));
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

    private static ListedFile File(string path, long size = 10, double secondsLater = 0, string? hash = null) =>
        new(path, size, Date.AddSeconds(secondsLater), hash);

    private static CompareState State(ListedFile left, ListedFile right, CompareMode mode = CompareMode.SizeAndDate, TimeSpan? window = null) =>
        Assert.Single(RcloneComparison.Compare([left], [right], mode, window ?? Window)).State;

    [Fact]
    public void OnOneSideOnly_SizeAndDateOfThatSide()
    {
        var items = RcloneComparison.Compare([File("a.txt", 3)], [File("b.txt", 5, 60)], CompareMode.SizeAndDate, Window);

        Assert.Equal(
            [
                new CompareItem("a.txt", CompareState.LeftOnly, LeftSize: 3, LeftDate: Date.LocalDateTime),
                new CompareItem("b.txt", CompareState.RightOnly, RightSize: 5, RightDate: Date.AddSeconds(60).LocalDateTime),
            ],
            items);
    }

    [Fact]
    public void OnBothSides_SizesAndDatesOfBoth()
    {
        var item = Assert.Single(RcloneComparison.Compare([File("a.txt", 3, 60)], [File("a.txt", 5)], CompareMode.SizeAndDate, Window));

        Assert.Equal(new CompareItem("a.txt", CompareState.LeftNewer, 3, Date.AddSeconds(60).LocalDateTime, 5, Date.LocalDateTime), item);
    }

    [Fact]
    public void SortedByPath_EachPathOnce()
    {
        var items = RcloneComparison.Compare(
            [File("b/z.txt"), File("a.txt"), File("a.txt")],
            [File("c.txt"), File("b/z.txt")],
            CompareMode.SizeAndDate, Window);

        Assert.Equal(["a.txt", "b/z.txt", "c.txt"], items.Select(i => i.Path));
    }

    [Fact]
    public void PathsMatchedWithTheirCase()
    {
        var items = RcloneComparison.Compare([File("Photo.jpg")], [File("photo.jpg")], CompareMode.SizeAndDate, Window);

        Assert.Equal([CompareState.LeftOnly, CompareState.RightOnly], items.Select(i => i.State));
    }

    // ------------------------------------------------------------------ Size and date

    [Theory]
    [InlineData(0)]
    [InlineData(0.9)]
    [InlineData(-1)]
    public void SizeAndDate_SameSize_DatesWithinTheWindow_Equal(double secondsLater)
    {
        Assert.Equal(CompareState.Equal, State(File("a", secondsLater: secondsLater), File("a")));
    }

    [Fact]
    public void SizeAndDate_LaterOnTheLeft_LeftNewer()
    {
        Assert.Equal(CompareState.LeftNewer, State(File("a", secondsLater: 5), File("a")));
    }

    [Fact]
    public void SizeAndDate_LaterOnTheRight_RightNewer()
    {
        Assert.Equal(CompareState.RightNewer, State(File("a"), File("a", secondsLater: 5)));
    }

    [Fact]
    public void SizeAndDate_OtherSize_SameDate_Conflict()
    {
        Assert.Equal(CompareState.Conflict, State(File("a", 10), File("a", 20)));
    }

    [Fact]
    public void SizeAndDate_NoDatesOnOneSide_SizeAlone()
    {
        Assert.Equal(CompareState.Equal,
            Assert.Single(RcloneComparison.Compare([File("a", 10, 3600)], [File("a", 10)], CompareMode.SizeAndDate, null)).State);
        // Other size: no dates to tell which side is newer
        Assert.Equal(CompareState.Conflict,
            Assert.Single(RcloneComparison.Compare([File("a", 10, 3600)], [File("a", 20)], CompareMode.SizeAndDate, null)).State);
    }

    // ------------------------------------------------------------------ Size only, checksum

    [Fact]
    public void SizeOnly_SameSize_OtherDate_Equal()
    {
        Assert.Equal(CompareState.Equal, State(File("a", 10, 3600), File("a", 10), CompareMode.SizeOnly));
    }

    [Fact]
    public void SizeOnly_OtherSize_NewerByDate()
    {
        Assert.Equal(CompareState.LeftNewer, State(File("a", 10, 3600), File("a", 20), CompareMode.SizeOnly));
    }

    [Fact]
    public void Checksum_SameHash_OtherDate_Equal()
    {
        Assert.Equal(CompareState.Equal, State(File("a", 10, 3600, "abc"), File("a", 10, 0, "ABC"), CompareMode.Checksum));
    }

    [Fact]
    public void Checksum_OtherHash_SameSize_NewerByDate()
    {
        Assert.Equal(CompareState.LeftNewer, State(File("a", 10, 3600, "abc"), File("a", 10, 0, "def"), CompareMode.Checksum));
    }

    [Fact]
    public void Checksum_HashMissingOnOneSide_SizeAlone()
    {
        Assert.Equal(CompareState.Equal, State(File("a", 10, 3600, "abc"), File("a", 10), CompareMode.Checksum));
        Assert.Equal(CompareState.LeftNewer, State(File("a", 10, 3600, "abc"), File("a", 20), CompareMode.Checksum));
    }

    // ------------------------------------------------------------------ Folders

    private static ListedFile Dir(string path) => new(path, 0, default, IsDir: true);

    [Fact]
    public void Folders_TheSidesTheyAreOn_EmptyOnesIncluded()
    {
        var items = RcloneComparison.Compare(
            [Dir("photos"), File("photos/a.jpg"), Dir("vide"), Dir("deux")], [Dir("photos"), File("photos/a.jpg"), Dir("archives"), Dir("deux")],
            CompareMode.SizeAndDate, Window);

        Assert.Equal(
            [
                CompareItem.Folder("archives", onLeft: false, onRight: true),
                CompareItem.Folder("deux", onLeft: true, onRight: true),
                CompareItem.Folder("photos", onLeft: true, onRight: true),
                new CompareItem("photos/a.jpg", CompareState.Equal, 10, Date.LocalDateTime, 10, Date.LocalDateTime),
                CompareItem.Folder("vide", onLeft: true, onRight: false),
            ],
            items);
    }

    [Fact]
    public void Folders_NotAsked_LeftOut_FilesUnchanged()
    {
        var items = RcloneComparison.Compare([Dir("vide"), File("a/b.txt")], [Dir("archives")], CompareMode.SizeAndDate, Window, folders: false);

        Assert.Equal([new CompareItem("a/b.txt", CompareState.LeftOnly, LeftSize: 10, LeftDate: Date.LocalDateTime)], items);
    }

    [Fact]
    public void Folders_AFolderAndAFileOfTheSameName_KeptApart()
    {
        // "notes" a folder in the source, a file in the destination: two different things
        var items = RcloneComparison.Compare([Dir("notes")], [File("notes")], CompareMode.SizeAndDate, Window);

        Assert.Equal([("notes", CompareState.RightOnly), ("notes/", CompareState.LeftOnly)], items.Select(i => (i.Path, i.State)));
    }
}
