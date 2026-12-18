using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareTreeTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0);

    private static IEnumerable<CompareEntry> All(IEnumerable<CompareEntry> entries) => entries.SelectMany(e => All(e.Children).Prepend(e));

    [Fact]
    public void Build_FoldersFromThePaths_InOrderOfAppearance()
    {
        var roots = CompareTree.Build([
            new CompareItem("b/x.txt", CompareState.LeftOnly, 1, Day),
            new CompareItem("a.txt", CompareState.Equal, 1, Day, 1, Day),
            new CompareItem("b/c/y.txt", CompareState.RightOnly, RightSize: 2, RightDate: Day),
            new CompareItem("b/z.txt", CompareState.LeftOnly, 3, Day),
        ]);

        Assert.Equal(["b", "a.txt"], roots.Select(r => r.Name));
        var b = roots[0];
        Assert.True(b.IsFolder);
        Assert.Equal(["x.txt", "c", "z.txt"], b.Children.Select(c => c.Name));
        Assert.Equal("b/c/y.txt", b.Children[1].Children.Single().RelativePath);
    }

    [Fact]
    public void Build_FileKeepsStateSizesAndDates()
    {
        var item = new CompareItem("dir/notes.md", CompareState.LeftNewer, 100, Day, 90, Day.AddDays(-3));

        var file = CompareTree.Build([item])[0].Children.Single();

        Assert.False(file.IsFolder);
        Assert.Equal((CompareState.LeftNewer, 100L, Day, 90L, Day.AddDays(-3)),
            (file.State, file.LeftSize!.Value, file.LeftDate!.Value, file.RightSize!.Value, file.RightDate!.Value));
    }

    [Fact]
    public void Build_ParentsSet_FoldersSharedBetweenTheirFiles()
    {
        var roots = CompareTree.Build([
            new CompareItem("a/b/1.txt", CompareState.LeftOnly, 1, Day),
            new CompareItem("a/b/2.txt", CompareState.LeftOnly, 1, Day),
        ]);

        var a = Assert.Single(roots);
        var b = Assert.Single(a.Children);
        Assert.Null(a.Parent);
        Assert.Same(a, b.Parent);
        Assert.All(b.Children, f => Assert.Same(b, f.Parent));
        Assert.Equal(2, b.Children.Count);
    }

    [Fact]
    public void Build_NamesAreCaseSensitive_LikeRclonePaths()
    {
        var roots = CompareTree.Build([
            new CompareItem("Docs/a.txt", CompareState.LeftOnly, 1, Day),
            new CompareItem("docs/a.txt", CompareState.RightOnly, RightSize: 1, RightDate: Day),
        ]);

        Assert.Equal(["Docs", "docs"], roots.Select(r => r.Name));
    }

    [Fact]
    public void Build_EmptyPathOrDoubledSlashes_Ignored()
    {
        var roots = CompareTree.Build([
            new CompareItem("", CompareState.Equal),
            new CompareItem("a//b.txt", CompareState.LeftOnly, 1, Day),
        ]);

        Assert.Equal("a/b.txt", Assert.Single(Assert.Single(roots).Children).RelativePath);
    }

    [Fact]
    public void Build_MockData_SameTreeAsThePreviewShows()
    {
        var roots = CompareTree.Build(RcloneMockData.ForPreview(Day));

        Assert.Equal(["Factures", "Projets", "Notes", "Ancien", "Budget 2026.xlsx", "CV.pdf", "Photo identité.jpg", "Archives 2020", "Vidéos", "Photos"], roots.Select(r => r.Name));
        // 1 100 photos + 10 year folders + "Photos" itself
        Assert.Equal(RcloneMockData.PhotoFolders * RcloneMockData.PhotosPerFolder + RcloneMockData.PhotoFolders + 1, All([roots[^1]]).Count());
    }

    // ------------------------------------------------------------------ Folders of the comparison

    [Fact]
    public void Build_EmptyFolder_CreatedOnItsSides()
    {
        var roots = CompareTree.Build([CompareItem.Folder("vide", onLeft: true, onRight: false)]);

        var vide = Assert.Single(roots);
        Assert.True(vide.IsFolder);
        Assert.Empty(vide.Children);
        Assert.Equal((true, false), (vide.OnLeft, vide.OnRight));
        Assert.Equal(CompareState.LeftOnly, vide.State);
    }

    [Fact]
    public void Build_FolderListedBeforeItsFiles_SameEntry_ItsSidesKept()
    {
        // The folder is in both, its only file in the destination
        var roots = CompareTree.Build([
            CompareItem.Folder("photos", onLeft: true, onRight: true),
            new CompareItem("photos/a.jpg", CompareState.RightOnly, RightSize: 1, RightDate: Day),
        ]);

        var photos = Assert.Single(roots);
        Assert.Equal(["a.jpg"], photos.Children.Select(c => c.Name));
        Assert.Equal((true, true), (photos.OnLeft, photos.OnRight));
    }

    [Fact]
    public void Build_NestedFolder_ParentsCreated_PresentWhereItIs()
    {
        var roots = CompareTree.Build([CompareItem.Folder("a/b/c", onLeft: false, onRight: true)]);

        var a = Assert.Single(roots);
        Assert.Equal(["a", "a/b", "a/b/c"], All(roots).Select(e => e.RelativePath));
        Assert.Equal((false, true), (a.OnLeft, a.OnRight));
    }

    [Fact]
    public void Build_WhatChangedSinceTheLastRun_Kept()
    {
        var roots = CompareTree.Build([
            new CompareItem("a.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Day) { Changed = ChangedSides.Right },
            CompareItem.Folder("vide", onLeft: false, onRight: true) with { Changed = ChangedSides.Left },
        ]);

        Assert.Equal([ChangedSides.Right, ChangedSides.Left], roots.Select(r => r.Changed));
    }
}
