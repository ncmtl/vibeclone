using VibeClone.Tests.Localization;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareFilterTests
{
    private static CompareEntry File(string name, CompareState state = CompareState.LeftNewer) => new()
    {
        Name = name, State = state, LeftSize = 1, RightSize = 1,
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

    private static CompareFilter Search(string text, bool hideEqual = false) => new(hideEqual, text);

    // ------------------------------------------------------------------ Matching names

    [Theory]
    [InlineData("notes.md", "notes", true)]
    [InlineData("notes.md", ".MD", true)]
    [InlineData("notes.md", "ote", true)]
    [InlineData("idées.md", "idee", true)]
    [InlineData("idees.md", "idées", true)]
    [InlineData("Réunions.md", "reunion", true)]
    [InlineData("notes.md", "todo", false)]
    [InlineData("notes.md", "  notes  ", true)]
    [InlineData("notes.md", "", true)]
    [InlineData("notes.md", "   ", true)]
    public void Matches_AnywhereInTheName_CaseAndAccentsIgnored(string name, string search, bool expected)
    {
        Assert.Equal(expected, Search(search).Matches(File(name)));
    }

    [Fact]
    public void Matches_InEnglish_CaseAndAccentsIgnored()
    {
        using var _ = TestLanguage.Use("en");

        Assert.True(Search("REUNION").Matches(File("Réunions.md")));
        Assert.False(Search("todo").Matches(File("notes.md")));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("a", true)]
    public void IsSearching_OnlyWithText(string search, bool expected)
    {
        Assert.Equal(expected, Search(search).IsSearching);
    }

    // ------------------------------------------------------------------ Rows kept

    [Fact]
    public void NoSearch_EverythingKept()
    {
        var file = File("a.txt", CompareState.Equal);
        Folder("dir", file);

        Assert.True(Search("").Keeps(file));
    }

    [Fact]
    public void Search_OtherFilesHidden_ParentFoldersOfAMatchKept()
    {
        var match = File("facture.pdf");
        var other = File("photo.jpg");
        var inner = Folder("2026", match, other);
        var outer = Folder("Docs", inner);
        var filter = Search("fact");

        Assert.True(filter.Keeps(match));
        Assert.False(filter.Keeps(other));
        Assert.True(filter.Keeps(inner));
        Assert.True(filter.Keeps(outer));
    }

    [Fact]
    public void Search_MatchingFolder_EverythingBelowKept()
    {
        var file = File("a.txt");
        var sub = Folder("sub", file);
        var folder = Folder("Factures", sub);
        var filter = Search("factures");

        Assert.True(filter.Keeps(folder));
        Assert.True(filter.Keeps(sub));
        Assert.True(filter.Keeps(file));
    }

    [Fact]
    public void Search_FolderWithoutMatch_Hidden()
    {
        var folder = Folder("Photos", File("a.jpg"), Folder("sub", File("b.jpg")));

        Assert.False(Search("facture").Keeps(folder));
    }

    [Fact]
    public void HideEqual_EqualMatchHidden_AndItsFolderToo()
    {
        var equal = File("facture.pdf", CompareState.Equal);
        var changed = File("photo.jpg");
        var folder = Folder("Docs", equal, changed);
        var filter = Search("facture", hideEqual: true);

        Assert.False(filter.Keeps(equal));
        // The folder has changes, but not among the search results
        Assert.False(filter.Keeps(folder));
    }

    [Fact]
    public void HideEqual_MatchingFolder_OnlyItsChangedFilesKept()
    {
        var equal = File("a.txt", CompareState.Equal);
        var changed = File("b.txt");
        Folder("Factures", equal, changed);
        var filter = Search("factures", hideEqual: true);

        Assert.False(filter.Keeps(equal));
        Assert.True(filter.Keeps(changed));
    }

    [Fact]
    public void HideEqual_WithoutSearch_EqualFilesAndFoldersHidden()
    {
        var equal = File("a.txt", CompareState.Equal);
        var allEqual = Folder("same", equal);
        var changed = File("b.txt");
        var mixed = Folder("mixed", File("c.txt", CompareState.Equal), changed);
        var filter = Search("", hideEqual: true);

        Assert.False(filter.Keeps(equal));
        Assert.False(filter.Keeps(allEqual));
        Assert.True(filter.Keeps(mixed));
        Assert.True(filter.Keeps(changed));
    }

    // ------------------------------------------------------------------ Counter cards

    private static CompareEntry WithAction(string name, SyncAction action, CompareState state = CompareState.LeftNewer)
    {
        var file = File(name, state);
        file.Action = action;
        return file;
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight, CompareActionFilter.ToRight, true)]
    [InlineData(SyncAction.CopyToLeft, CompareActionFilter.ToRight, false)]
    [InlineData(SyncAction.CopyToLeft, CompareActionFilter.ToLeft, true)]
    [InlineData(SyncAction.DeleteLeft, CompareActionFilter.Delete, true)]
    [InlineData(SyncAction.DeleteRight, CompareActionFilter.Delete, true)]
    [InlineData(SyncAction.CopyToRight, CompareActionFilter.Delete, false)]
    [InlineData(SyncAction.Skip, CompareActionFilter.Skip, true)]
    [InlineData(SyncAction.None, CompareActionFilter.Skip, false)]
    [InlineData(SyncAction.CopyToRight, CompareActionFilter.Transfer, true)]
    [InlineData(SyncAction.CopyToLeft, CompareActionFilter.Transfer, true)]
    [InlineData(SyncAction.DeleteRight, CompareActionFilter.Transfer, false)]
    [InlineData(SyncAction.Skip, CompareActionFilter.Transfer, false)]
    public void IsIn_CardOfEachAction(SyncAction action, CompareActionFilter card, bool expected)
    {
        Assert.Equal(expected, CompareFilter.IsIn(action, card));
    }

    [Fact]
    public void Card_OnlyItsFiles_AndFoldersHoldingThem()
    {
        var copy = WithAction("a.txt", SyncAction.CopyToRight);
        var delete = WithAction("b.txt", SyncAction.DeleteRight);
        var withCopy = Folder("withCopy", copy, delete);
        var deletesOnly = Folder("deletesOnly", WithAction("c.txt", SyncAction.DeleteRight));
        var filter = new CompareFilter(HideEqual: false, "", CompareActionFilter.ToRight);

        Assert.True(filter.Keeps(copy));
        Assert.False(filter.Keeps(delete));
        Assert.True(filter.Keeps(withCopy));
        Assert.False(filter.Keeps(deletesOnly));
    }

    [Fact]
    public void Card_EqualFilesNeverIn_EvenWhenShown()
    {
        var equal = WithAction("same.txt", SyncAction.None, CompareState.Equal);
        Folder("dir", equal);

        Assert.False(new CompareFilter(HideEqual: false, "", CompareActionFilter.Skip).Keeps(equal));
    }

    [Fact]
    public void Card_FilesDoneByARun_NoLongerIn()
    {
        var done = WithAction("done.txt", SyncAction.CopyToRight);
        done.Done = SyncAction.CopyToRight;
        var left = WithAction("left.txt", SyncAction.CopyToRight);
        var allDone = Folder("allDone", done);
        Folder("other", left);
        var filter = new CompareFilter(HideEqual: false, "", CompareActionFilter.ToRight);

        Assert.False(filter.Keeps(done));
        Assert.False(filter.Keeps(allDone));
        Assert.True(filter.Keeps(left));
        // Without a card, the files done stay shown
        Assert.True(new CompareFilter(HideEqual: true, "").Keeps(done));
    }

    [Fact]
    public void Card_CombinedWithSearch()
    {
        var match = WithAction("facture.pdf", SyncAction.CopyToRight);
        var otherAction = WithAction("facture-old.pdf", SyncAction.Skip);
        var otherName = WithAction("photo.jpg", SyncAction.CopyToRight);
        Folder("dir", match, otherAction, otherName);
        var filter = new CompareFilter(HideEqual: true, "facture", CompareActionFilter.ToRight);

        Assert.True(filter.Keeps(match));
        Assert.False(filter.Keeps(otherAction));
        Assert.False(filter.Keeps(otherName));
    }

    [Fact]
    public void Card_MatchingFolder_OnlyFilesOfTheCardBelowIt()
    {
        var copy = WithAction("a.txt", SyncAction.CopyToRight);
        var skip = WithAction("b.txt", SyncAction.Skip);
        Folder("Factures", copy, skip);
        var filter = new CompareFilter(HideEqual: true, "factures", CompareActionFilter.ToRight);

        Assert.True(filter.Keeps(copy));
        Assert.False(filter.Keeps(skip));
    }

    [Fact]
    public void Card_FoldersHoldingItsFilesUnfolded()
    {
        var inner = Folder("inner", WithAction("a.txt", SyncAction.DeleteRight));
        var outer = Folder("outer", inner);
        var other = Folder("other", WithAction("b.txt", SyncAction.CopyToRight));

        var folders = new CompareFilter(HideEqual: true, "", CompareActionFilter.Delete).FoldersToExpand([outer, other]).ToList();

        Assert.Equal([outer, inner], folders);
    }

    // ------------------------------------------------------------------ Empty grid message

    [Theory]
    [InlineData(true, "", null, "Aucune différence : la source et la destination sont identiques.")]
    [InlineData(true, " todo ", null, "Aucun nom ne contient « todo » parmi les fichiers modifiés.")]
    [InlineData(false, "todo", null, "Aucun nom ne contient « todo ».")]
    [InlineData(true, "", CompareActionFilter.Delete, "Aucun fichier à supprimer.")]
    [InlineData(true, "", CompareActionFilter.Skip, "Aucun fichier ignoré.")]
    [InlineData(true, "", CompareActionFilter.ToLeft, "Aucun fichier à copier vers la source.")]
    [InlineData(false, "", CompareActionFilter.Transfer, "Aucun fichier à transférer.")]
    [InlineData(true, "todo", CompareActionFilter.Skip, "Aucun nom ne contient « todo » parmi les fichiers ignorés.")]
    [InlineData(false, "todo", CompareActionFilter.ToRight, "Aucun nom ne contient « todo » parmi les fichiers à copier vers la destination.")]
    public void EmptyMessage_SaysWhichFilterLeftNothing(bool hideEqual, string search, CompareActionFilter? card, string expected)
    {
        Assert.Equal(expected, new CompareFilter(hideEqual, search, card).EmptyMessage);
    }

    // ------------------------------------------------------------------ Rows shown, in order

    [Fact]
    public void VisibleRows_DepthFirst_InTheTreeOrder()
    {
        var a = File("a.txt");
        var b = File("b.txt");
        var sub = Folder("sub", b);
        var dir = Folder("dir", a, sub);
        var root = File("root.txt");

        Assert.Equal([dir, a, sub, b, root], Search("").VisibleRows([dir, root]));
    }

    [Fact]
    public void VisibleRows_FoldedFolderShown_ItsContentNot()
    {
        var sub = Folder("sub", File("b.txt"));
        var dir = Folder("dir", File("a.txt"), sub);
        sub.IsExpanded = false;

        Assert.Equal(["dir", "a.txt", "sub"], Search("").VisibleRows([dir]).Select(e => e.Name));
    }

    [Fact]
    public void VisibleRows_SameAsShowsForEveryEntry()
    {
        // Filters, a search and a folded folder together: the walk keeps exactly what Shows keeps
        var tree = new[]
        {
            Folder("Factures", File("facture-1.pdf"), File("facture-2.pdf", CompareState.Equal), Folder("vieux", File("facture-0.pdf"))),
            Folder("Photos", File("a.jpg"), Folder("plié", File("facture-photo.jpg"))),
            File("facture-racine.pdf", CompareState.Equal),
        };
        tree[1].Children.OfType<CompareEntry>().Single(c => c.Name == "plié").IsExpanded = false;
        var all = tree.SelectMany(Flatten).ToList();

        foreach (var filter in new[] { Search(""), Search("", hideEqual: true), Search("facture", hideEqual: true), Search("photo"), Search("vieux") })
            Assert.Equal(all.Where(filter.Shows), filter.VisibleRows(tree));
    }

    private static IEnumerable<CompareEntry> Flatten(CompareEntry entry) => entry.Children.SelectMany(Flatten).Prepend(entry);

    // ------------------------------------------------------------------ Folding

    [Fact]
    public void Shows_FalseInsideAFoldedFolder()
    {
        var file = File("facture.pdf");
        var inner = Folder("2026", file);
        var outer = Folder("Docs", inner);
        outer.IsExpanded = false;

        Assert.False(Search("facture").Shows(file));
        Assert.False(Search("facture").Shows(inner));
        Assert.True(Search("facture").Shows(outer));
    }

    [Fact]
    public void FoldersToExpand_FoldersHoldingAKeptMatch()
    {
        var match = File("facture.pdf");
        var inner = Folder("2026", match);
        var outer = Folder("Docs", inner);
        var photos = Folder("Photos", File("a.jpg"));
        var equalMatch = Folder("Old", File("facture-old.pdf", CompareState.Equal));

        var folders = Search("facture", hideEqual: true).FoldersToExpand([outer, photos, equalMatch]).ToList();

        Assert.Equal([outer, inner], folders);
    }

    [Fact]
    public void FoldersToExpand_NoneWithoutSearch()
    {
        var folder = Folder("Docs", File("a.txt"));

        Assert.Empty(Search(" ").FoldersToExpand([folder]));
    }

    // ------------------------------------------------------------------ Empty folders

    private static CompareEntry Listed(CompareEntry folder, bool left, bool right)
    {
        (folder.ListedOnLeft, folder.ListedOnRight) = (left, right);
        folder.State = left && right ? CompareState.Equal : left ? CompareState.LeftOnly : CompareState.RightOnly;
        folder.Action = SyncActions.Default(folder.State, SyncMode.Sync);
        return folder;
    }

    [Fact]
    public void HideEqual_EmptyFolderOnOneSide_Shown_WithItsParent()
    {
        var empty = Listed(Folder("vide"), left: true, right: false);
        var parent = Listed(Folder("projets", empty, File("a.txt", CompareState.Equal)), left: true, right: true);

        var rows = new CompareFilter(HideEqual: true, "").VisibleRows([parent]);

        Assert.Equal(["projets", "vide"], rows.Select(r => r.Name));
    }

    [Fact]
    public void HideEqual_EmptyFolderOnBothSides_Hidden()
    {
        var empty = Listed(Folder("vide"), left: true, right: true);

        Assert.Empty(new CompareFilter(HideEqual: true, "").VisibleRows([empty]));
    }

    [Fact]
    public void EqualShown_EmptyFolderOnBothSides_Shown()
    {
        var empty = Listed(Folder("vide"), left: true, right: true);

        Assert.Equal([empty], new CompareFilter(HideEqual: false, "").VisibleRows([empty]));
    }

    [Fact]
    public void Card_EmptyFolderToCreate_InTheCopyCardOnly()
    {
        // An empty folder has an action of its own, like a file: creating it is a copy
        var empty = Listed(Folder("vide"), left: true, right: false);

        Assert.Equal([empty], new CompareFilter(HideEqual: true, "", CompareActionFilter.ToRight).VisibleRows([empty]));
        Assert.Empty(new CompareFilter(HideEqual: true, "", CompareActionFilter.Delete).VisibleRows([empty]));
    }

    [Fact]
    public void Card_EmptyFolderToRemove_InTheDeleteCard()
    {
        var empty = Listed(Folder("vide"), left: false, right: true);

        Assert.Equal([empty], new CompareFilter(HideEqual: true, "", CompareActionFilter.Delete).VisibleRows([empty]));
    }
}
