using System.Text;
using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>RcloneBisyncListings: the listings rclone bisync keeps in its working folder, and what they tell of a comparison.</summary>
public sealed class RcloneBisyncListingsTests : IDisposable
{
    private static readonly DateTimeOffset Old = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Recent = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly string _workDir = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    private readonly SyncRequest _job;

    public RcloneBisyncListingsTests() => _job = new SyncRequest { Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Bisync, BisyncWorkDir = _workDir };

    public void Dispose()
    {
        if (Directory.Exists(_workDir)) Directory.Delete(_workDir, recursive: true);
    }

    private const string Session = "C__Docs..nas_docs";

    /// <summary>A listing as rclone writes it.</summary>
    private static string[] Listing(params string[] lines) => ["# bisync listing v1 from 2026-12-13T01:19:30.906061400+0000", .. lines];

    private static string Line(string path, long size = 10, string date = "2026-11-01T10:00:00.000000000+0000", bool dir = false) =>
        $"{(dir ? "d" : "-")} {size,8} - - {date} \"{path}\"";

    private void WriteSession(string session, string[] left, string[] right)
    {
        Directory.CreateDirectory(_workDir);
        System.IO.File.WriteAllLines(Path.Combine(_workDir, session + ".path1.lst"), left, new UTF8Encoding(false));
        System.IO.File.WriteAllLines(Path.Combine(_workDir, session + ".path2.lst"), right, new UTF8Encoding(false));
    }

    private static BisyncListed File(string path, long size = 10, DateTimeOffset? date = null) => new(path, false, size, date ?? Old);

    private static BisyncListings Listings(BisyncListed[] left, BisyncListed[] right) =>
        new(left.ToDictionary(e => e.Path, StringComparer.Ordinal), right.ToDictionary(e => e.Path, StringComparer.Ordinal));

    /// <summary>The same files on both sides at the last run.</summary>
    private static BisyncListings Agreed(params BisyncListed[] files) => Listings(files, files);

    private static CompareItem Both(string path, CompareState state = CompareState.Equal, long left = 10, DateTimeOffset? leftDate = null,
        long right = 10, DateTimeOffset? rightDate = null) =>
        new(path, state, left, (leftDate ?? Old).LocalDateTime, right, (rightDate ?? Old).LocalDateTime);

    private static CompareItem LeftOnly(string path) => new(path, CompareState.LeftOnly, LeftSize: 10, LeftDate: Old.LocalDateTime);
    private static CompareItem RightOnly(string path) => new(path, CompareState.RightOnly, RightSize: 10, RightDate: Old.LocalDateTime);

    private static ChangedSides? ChangedOf(List<CompareItem> items, string path) => items.Single(i => i.Path == path).Changed;

    // ------------------------------------------------------------------ Reading

    [Fact]
    public void Parse_FilesAndFolders_AsRcloneWritesThem()
    {
        var entries = RcloneBisyncListings.Parse(Listing(
            "-        2 - - 2026-12-13T01:57:16.897144300+0000 \"f.txt\"",
            "d       -1 - - 2026-12-13T01:57:16.891474800+0000 \"vide\"",
            "-     1024 abc123 id 2026-12-13T02:00:00.5+0100 \"sous/b c.txt\""))!;

        Assert.Equal(new BisyncListed("f.txt", false, 2, new DateTimeOffset(2026, 12, 13, 1, 57, 16, TimeSpan.Zero).AddTicks(8971443)), entries["f.txt"]);
        Assert.True(entries["vide"].IsDir);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 2, 0, 0, 500, TimeSpan.FromHours(1)), entries["sous/b c.txt"].ModTime);
        Assert.Equal(1024, entries["sous/b c.txt"].Size);
    }

    [Theory]
    [InlineData("pas un listing")]
    [InlineData("")]
    [InlineData("# bisync listing v1 from 2026-12-13T01:19:30+0000|ligne illisible")]
    [InlineData("# bisync listing v1 from 2026-12-13T01:19:30+0000|-  2 - - pas-une-date \"f.txt\"")]
    public void Parse_NotAListing_Null(string lines)
    {
        Assert.Null(RcloneBisyncListings.Parse(lines.Length == 0 ? [] : lines.Split('|')));
    }

    [Theory]
    [InlineData(@"f.txt", "f.txt")]
    [InlineData(@"été \uf022q\uf022.txt", "été \uf022q\uf022.txt")]
    [InlineData(@"a\""b\\c\td", "a\"b\\c\td")]
    [InlineData(@"\xc3\xa9", "é")]
    [InlineData(@"\U0001F600", "😀")]
    public void Unquote_LikeGo(string quoted, string expected)
    {
        Assert.Equal(expected, RcloneBisyncListings.Unquote(quoted));
    }

    [Theory]
    [InlineData(@"fin\")]
    [InlineData(@"\q")]
    [InlineData(@"\x4")]
    public void Unquote_NotQuoted_Null(string quoted)
    {
        Assert.Null(RcloneBisyncListings.Unquote(quoted));
    }

    [Fact]
    public void Find_TheSessionWithItsTwoListings()
    {
        Assert.Null(RcloneBisyncListings.Find(_workDir));
        Assert.Null(RcloneBisyncListings.Find(null));
        Directory.CreateDirectory(_workDir);
        System.IO.File.WriteAllLines(Path.Combine(_workDir, "seul.path1.lst"), Listing());
        Assert.Null(RcloneBisyncListings.Find(_workDir));

        WriteSession(Session, Listing(), Listing());

        Assert.Equal(Path.Combine(_workDir, Session + ".path1.lst"), RcloneBisyncListings.Find(_workDir));
    }

    [Fact]
    public void Load_BothSides()
    {
        WriteSession(Session, Listing(Line("a.txt"), Line("gauche.txt")), Listing(Line("a.txt")));

        var listings = RcloneBisyncListings.Load(_job)!;

        Assert.Equal(["a.txt", "gauche.txt"], listings.Left.Keys.Order());
        Assert.Equal(["a.txt"], listings.Right.Keys);
    }

    [Fact]
    public void Load_NoneOrUnreadable_Null()
    {
        Assert.Null(RcloneBisyncListings.Load(_job));
        Assert.Null(RcloneBisyncListings.Load(_job with { BisyncWorkDir = null }));

        WriteSession(Session, Listing(Line("a.txt")), ["illisible"]);

        Assert.Null(RcloneBisyncListings.Load(_job));
    }

    // ------------------------------------------------------------------ Apply

    [Fact]
    public void Apply_NoListings_Unchanged()
    {
        CompareItem[] items = [LeftOnly("a.txt"), RightOnly("b.txt")];

        Assert.Equal(items, RcloneBisyncListings.Apply(items, null));
    }

    [Fact]
    public void Apply_NewOnOneSide_ChangedThere()
    {
        var items = RcloneBisyncListings.Apply([LeftOnly("nouveau-l.txt"), RightOnly("nouveau-r.txt"), Both("x.txt")], Agreed(File("x.txt")));

        Assert.Equal(ChangedSides.Left, ChangedOf(items, "nouveau-l.txt"));
        Assert.Equal(ChangedSides.Right, ChangedOf(items, "nouveau-r.txt"));
        Assert.Equal(ChangedSides.None, ChangedOf(items, "x.txt"));
    }

    [Fact]
    public void Apply_DeletedOnOneSide_ChangedThere()
    {
        var items = RcloneBisyncListings.Apply([LeftOnly("supprimé-r.txt"), RightOnly("supprimé-l.txt")],
            Agreed(File("supprimé-r.txt"), File("supprimé-l.txt")));

        Assert.Equal(ChangedSides.Right, ChangedOf(items, "supprimé-r.txt"));
        Assert.Equal(ChangedSides.Left, ChangedOf(items, "supprimé-l.txt"));
    }

    [Fact]
    public void Apply_EachSideAgainstItsOwnListing()
    {
        // Left only at the last run (a file the run could not copy): still new on the left, nothing on the right
        var items = RcloneBisyncListings.Apply([LeftOnly("a.txt")], Listings([File("a.txt")], []));

        Assert.Equal(ChangedSides.None, ChangedOf(items, "a.txt"));
    }

    [Fact]
    public void Apply_ModifiedOnOneSide_ChangedThere_EvenOlder()
    {
        var items = RcloneBisyncListings.Apply([Both("a.txt", CompareState.RightNewer, left: 8, leftDate: Old.AddDays(-30))], Agreed(File("a.txt")));

        var item = Assert.Single(items);
        Assert.Equal(ChangedSides.Left, item.Changed);
        Assert.Equal(CompareState.RightNewer, item.State);
    }

    [Fact]
    public void Apply_SizeOrDate_DateWithinAMillisecond_Same()
    {
        var items = RcloneBisyncListings.Apply(
        [
            Both("taille.txt", CompareState.Conflict, left: 11),
            Both("date.txt", CompareState.LeftNewer, leftDate: Old.AddSeconds(1)),
            Both("arrondi.txt", leftDate: Old.AddTicks(3)),
        ], Agreed(File("taille.txt"), File("date.txt"), File("arrondi.txt")));

        Assert.Equal(ChangedSides.Left, ChangedOf(items, "taille.txt"));
        Assert.Equal(ChangedSides.Left, ChangedOf(items, "date.txt"));
        Assert.Equal(ChangedSides.None, ChangedOf(items, "arrondi.txt"));
    }

    [Fact]
    public void Apply_ModifiedOnBothSides_StillDifferent_Conflict()
    {
        var items = RcloneBisyncListings.Apply([Both("a.txt", CompareState.LeftNewer, left: 11, leftDate: Recent, right: 12)], Agreed(File("a.txt")));

        var item = Assert.Single(items);
        Assert.Equal(ChangedSides.Both, item.Changed);
        Assert.Equal(CompareState.Conflict, item.State);
    }

    [Fact]
    public void Apply_SameChangeOnBothSides_StaysEqual()
    {
        var items = RcloneBisyncListings.Apply([Both("a.txt", left: 11, right: 11)], Agreed(File("a.txt")));

        Assert.Equal(CompareState.Equal, Assert.Single(items).State);
    }

    [Fact]
    public void Apply_Folders_OnlyWhereTheyAre()
    {
        var folder = new BisyncListed("supprimé", true, -1, Old);
        var items = RcloneBisyncListings.Apply(
            [CompareItem.Folder("supprimé", onLeft: true, onRight: false), CompareItem.Folder("nouveau", onLeft: false, onRight: true)],
            Agreed(folder));

        Assert.Equal(ChangedSides.Right, ChangedOf(items, "supprimé/"));
        Assert.Equal(ChangedSides.Right, ChangedOf(items, "nouveau/"));
    }
}
