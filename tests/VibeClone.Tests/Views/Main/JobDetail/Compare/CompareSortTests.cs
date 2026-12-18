using VibeClone.Tests.Localization;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareSortTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0);

    /// <summary>File present on the source (left) and/or destination (right) side, with a size and an age in days.</summary>
    private static CompareEntry File(string name, long? left = null, long? right = null, double? leftAge = null, double? rightAge = null) => new()
    {
        Name = name,
        LeftSize = left ?? (leftAge is null ? null : 1),
        RightSize = right ?? (rightAge is null ? null : 1),
        LeftDate = left is null && leftAge is null ? null : Day.AddDays(-(leftAge ?? 0)),
        RightDate = right is null && rightAge is null ? null : Day.AddDays(-(rightAge ?? 0)),
    };

    private static CompareEntry Folder(string name, params CompareEntry[] children)
    {
        var folder = new CompareEntry { Name = name, IsFolder = true };
        foreach (var child in children)
        {
            child.Parent = folder;
            folder.Children.Add(child);
        }
        return folder;
    }

    private static List<string> Sorted(CompareSort sort, params CompareEntry[] entries)
    {
        var list = entries.ToList();
        sort.Apply(list);
        return list.Select(e => e.Name).ToList();
    }

    private static CompareSort By(CompareSortColumn column, CompareSide side = CompareSide.Left, bool descending = false) =>
        new(column, side, descending);

    // ------------------------------------------------------------------ Names

    [Fact]
    public void Default_ByNameAscending()
    {
        Assert.Equal(new CompareSort(CompareSortColumn.Name, CompareSide.Left, false), CompareSort.Default);
    }

    [Fact]
    public void Name_IgnoresCase()
    {
        Assert.Equal(["alpha", "Beta", "gamma"], Sorted(CompareSort.Default, File("gamma", 1), File("Beta", 1), File("alpha", 1)));
    }

    [Fact]
    public void Name_NumbersInNaturalOrder()
    {
        Assert.Equal(["photo-2.jpg", "photo-10.jpg"], Sorted(CompareSort.Default, File("photo-10.jpg", 1), File("photo-2.jpg", 1)));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public void Name_OrderOfTheInterfaceLanguage(string language)
    {
        using var _ = TestLanguage.Use(language);

        Assert.Equal(["éclair", "Étude", "photo-2.jpg", "photo-10.jpg"],
            Sorted(CompareSort.Default, File("photo-10.jpg", 1), File("Étude", 1), File("photo-2.jpg", 1), File("éclair", 1)));
    }

    [Fact]
    public void Name_AccentsNextToTheirLetter()
    {
        Assert.Equal(["idées.md", "image.png", "zèbre.txt"], Sorted(CompareSort.Default, File("zèbre.txt", 1), File("image.png", 1), File("idées.md", 1)));
    }

    [Fact]
    public void Name_Descending()
    {
        Assert.Equal(["c", "b", "a"], Sorted(By(CompareSortColumn.Name, descending: true), File("a", 1), File("c", 1), File("b", 1)));
    }

    [Fact]
    public void Name_FileMissingOnOneSide_SortedByItsNameAnyway()
    {
        Assert.Equal(["a", "b", "c"], Sorted(CompareSort.Default, File("c", left: 1), File("a", right: 1), File("b", 1, 1)));
    }

    // ------------------------------------------------------------------ Folders

    [Theory]
    [InlineData(CompareSortColumn.Name, false)]
    [InlineData(CompareSortColumn.Name, true)]
    [InlineData(CompareSortColumn.Size, true)]
    [InlineData(CompareSortColumn.Date, false)]
    public void Folders_AlwaysBeforeFiles(CompareSortColumn column, bool descending)
    {
        var sorted = Sorted(By(column, descending: descending), File("a.txt", 999_999, leftAge: 0), Folder("z", File("x", 1, leftAge: 10)));

        Assert.Equal(["z", "a.txt"], sorted);
    }

    [Fact]
    public void Folders_ChildrenSortedToo_TheyStayInTheirFolder()
    {
        var inner = Folder("inner", File("b", 1), File("a", 1));
        var outer = Folder("outer", File("z", 1), inner, File("c", 1));
        var roots = new List<CompareEntry> { File("root.txt", 1), outer };

        CompareSort.Default.Apply(roots);

        Assert.Equal(["outer", "root.txt"], roots.Select(e => e.Name));
        Assert.Equal(["inner", "c", "z"], outer.Children.Select(e => e.Name));
        Assert.Equal(["a", "b"], inner.Children.Select(e => e.Name));
    }

    [Fact]
    public void Folders_BySize_TotalOfTheirFilesOnThatSide()
    {
        var small = Folder("small", File("a", left: 100, right: 5_000));
        var big = Folder("big", File("a", left: 300), File("b", left: 300));

        Assert.Equal(["small", "big"], Sorted(By(CompareSortColumn.Size), big, small));
        Assert.Equal(["big", "small"], Sorted(By(CompareSortColumn.Size, CompareSide.Left, descending: true), small, big));
        // Destination side: only "small" has files there
        Assert.Equal(["small", "big"], Sorted(By(CompareSortColumn.Size, CompareSide.Right, descending: true), big, small));
    }

    [Fact]
    public void Folders_ByDate_MostRecentFileOnThatSide()
    {
        var recent = Folder("recent", File("old", leftAge: 100), File("new", leftAge: 1));
        var old = Folder("old", File("a", leftAge: 50));

        Assert.Equal(["recent", "old"], Sorted(By(CompareSortColumn.Date, descending: true), old, recent));
    }

    // ------------------------------------------------------------------ Size and date

    [Fact]
    public void Size_AscendingAndDescending_OnTheChosenSide()
    {
        var a = File("a", left: 10, right: 300);
        var b = File("b", left: 200, right: 20);
        var c = File("c", left: 3000, right: 1);

        Assert.Equal(["a", "b", "c"], Sorted(By(CompareSortColumn.Size), c, a, b));
        Assert.Equal(["c", "b", "a"], Sorted(By(CompareSortColumn.Size, descending: true), a, c, b));
        Assert.Equal(["c", "b", "a"], Sorted(By(CompareSortColumn.Size, CompareSide.Right), a, b, c));
    }

    [Fact]
    public void Date_AscendingIsOldestFirst()
    {
        Assert.Equal(["old", "new"], Sorted(By(CompareSortColumn.Date), File("new", leftAge: 1), File("old", leftAge: 30)));
        Assert.Equal(["new", "old"], Sorted(By(CompareSortColumn.Date, descending: true), File("old", leftAge: 30), File("new", leftAge: 1)));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public void Date_ByValueNotByDisplayedText(string language)
    {
        using var _ = TestLanguage.Use(language);
        // Shown "21/11/26" and "27/10/25" in French: sorted as text, the 2026 date would come first.
        var recent = File("recent", leftAge: 10);
        var older = File("older", leftAge: 400);
        var today = File("today", leftAge: 0);

        Assert.Equal(["older", "recent", "today"], Sorted(By(CompareSortColumn.Date), today, recent, older));
    }

    [Theory]
    [InlineData(CompareSortColumn.Size, false)]
    [InlineData(CompareSortColumn.Size, true)]
    [InlineData(CompareSortColumn.Date, false)]
    [InlineData(CompareSortColumn.Date, true)]
    public void MissingOnSortedSide_AlwaysLast(CompareSortColumn column, bool descending)
    {
        var sorted = Sorted(By(column, CompareSide.Right, descending),
            File("onlyLeft", left: 5, leftAge: 2), File("x", 1, 100, 3, 4), File("y", 1, 200, 5, 6),
            Folder("emptyRight", File("f", left: 1)), Folder("full", File("f", 1, 1, 1, 1)));

        Assert.Equal("full", sorted[0]);
        Assert.Equal("emptyRight", sorted[1]);
        Assert.Equal("onlyLeft", sorted[^1]);
    }

    [Fact]
    public void SameSize_ThenByName()
    {
        Assert.Equal(["a", "b", "c"], Sorted(By(CompareSortColumn.Size, descending: true), File("c", 10), File("a", 10), File("b", 10)));
    }

    // ------------------------------------------------------------------ Header clicks

    [Fact]
    public void Click_SameColumn_Reverses()
    {
        var sort = By(CompareSortColumn.Size, CompareSide.Right, descending: true);

        Assert.Equal(By(CompareSortColumn.Size, CompareSide.Right, false), sort.Click(CompareSortColumn.Size, CompareSide.Right));
        Assert.Equal(sort, sort.Click(CompareSortColumn.Size, CompareSide.Right).Click(CompareSortColumn.Size, CompareSide.Right));
    }

    [Fact]
    public void Click_NewColumn_NameAscending_SizeAndDateDescending()
    {
        var sort = CompareSort.Default;

        Assert.Equal(By(CompareSortColumn.Size, CompareSide.Left, true), sort.Click(CompareSortColumn.Size, CompareSide.Left));
        Assert.Equal(By(CompareSortColumn.Date, CompareSide.Right, true), sort.Click(CompareSortColumn.Date, CompareSide.Right));
        Assert.Equal(By(CompareSortColumn.Name, CompareSide.Right, false),
            By(CompareSortColumn.Date, CompareSide.Right, false).Click(CompareSortColumn.Name, CompareSide.Right));
    }

    [Fact]
    public void Click_SameColumnOtherSide_SizeStartsOver()
    {
        var sort = By(CompareSortColumn.Size, CompareSide.Left, descending: true);

        Assert.Equal(By(CompareSortColumn.Size, CompareSide.Right, true), sort.Click(CompareSortColumn.Size, CompareSide.Right));
    }

    [Fact]
    public void Click_NameOfTheOtherSide_Reverses()
    {
        // Names are the same on both sides: the other side's name header reverses the order.
        Assert.Equal(By(CompareSortColumn.Name, CompareSide.Right, true), CompareSort.Default.Click(CompareSortColumn.Name, CompareSide.Right));
    }

    [Fact]
    public void HeaderText_ArrowOnTheSortedColumnOnly()
    {
        var sort = By(CompareSortColumn.Date, CompareSide.Right, descending: true);

        Assert.Equal("Modifié ▼", sort.HeaderText("Modifié", CompareSortColumn.Date, CompareSide.Right));
        Assert.Equal("Modifié", sort.HeaderText("Modifié", CompareSortColumn.Date, CompareSide.Left));
        Assert.Equal("Taille", sort.HeaderText("Taille", CompareSortColumn.Size, CompareSide.Right));
        Assert.Equal("Source ▲", CompareSort.Default.HeaderText("Source", CompareSortColumn.Name, CompareSide.Left));
    }
}
