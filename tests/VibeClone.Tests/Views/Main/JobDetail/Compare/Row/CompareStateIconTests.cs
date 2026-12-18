using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

public class CompareStateIconTests
{
    private static CompareEntry File(CompareState state) => new()
    {
        Name = "f.txt",
        State = state,
        LeftSize = state == CompareState.RightOnly ? null : 10,
        RightSize = state == CompareState.LeftOnly ? null : 10,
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

    [Theory]
    [InlineData(CompareState.LeftOnly, "+", CompareStateKind.Added, "Présent uniquement dans la source")]
    [InlineData(CompareState.RightOnly, "−", CompareStateKind.Missing, "Présent uniquement dans la destination")]
    [InlineData(CompareState.LeftNewer, "≠", CompareStateKind.Modified, "Modifié : plus récent dans la source")]
    [InlineData(CompareState.RightNewer, "≠", CompareStateKind.Modified, "Modifié : plus récent dans la destination")]
    [InlineData(CompareState.Conflict, "⚠", CompareStateKind.Conflict, "Conflit : modifié des deux côtés depuis la dernière synchro")]
    public void File_IconPerState(CompareState state, string glyph, CompareStateKind kind, string tip)
    {
        Assert.Equal(new CompareStateIcon(glyph, kind, tip), CompareStateIcon.For(File(state)));
    }

    [Fact]
    public void File_Equal_NoIcon()
    {
        Assert.Null(CompareStateIcon.For(File(CompareState.Equal)));
    }

    [Theory]
    [InlineData(CompareState.LeftOnly, SyncAction.CopyToRight)]
    [InlineData(CompareState.RightNewer, SyncAction.CopyToLeft)]
    [InlineData(CompareState.Conflict, SyncAction.CopyToRight)]
    public void File_DoneByARun_NoIcon(CompareState state, SyncAction done)
    {
        var file = File(state);
        file.Done = done;

        Assert.Null(CompareStateIcon.For(file));
    }

    [Fact]
    public void Folder_DoneByARun_NoIcon()
    {
        var copied = File(CompareState.LeftOnly);
        copied.Done = SyncAction.CopyToRight;

        Assert.Null(CompareStateIcon.For(Folder(copied, File(CompareState.Equal))));
    }

    [Fact]
    public void Folder_ConflictResolvedByARun_NoLongerCounted()
    {
        var resolved = File(CompareState.Conflict);
        resolved.Done = SyncAction.CopyToRight;

        Assert.Equal("Contient 1 conflit", CompareStateIcon.For(Folder(resolved, File(CompareState.Conflict)))?.Tip);
    }

    [Fact]
    public void Folder_OnlyInSource_Plus()
    {
        var icon = CompareStateIcon.For(Folder(File(CompareState.LeftOnly), File(CompareState.LeftOnly)));

        Assert.Equal(new CompareStateIcon("+", CompareStateKind.Added, "Dossier présent uniquement dans la source"), icon);
    }

    [Fact]
    public void Folder_OnlyInDestination_Minus()
    {
        var icon = CompareStateIcon.For(Folder(Folder(File(CompareState.RightOnly))));

        Assert.Equal("−", icon?.Glyph);
        Assert.Equal("Dossier présent uniquement dans la destination", icon?.Tip);
    }

    [Fact]
    public void Folder_OnBothSides_WithConflicts_WarningWithCount()
    {
        Assert.Equal("Contient 1 conflit", CompareStateIcon.For(Folder(File(CompareState.Conflict), File(CompareState.LeftOnly)))?.Tip);
        Assert.Equal("Contient 2 conflits", CompareStateIcon.For(Folder(File(CompareState.Conflict), Folder(File(CompareState.Conflict))))?.Tip);
        Assert.Equal(CompareStateKind.Conflict, CompareStateIcon.For(Folder(File(CompareState.Conflict)))?.Kind);
    }

    [Fact]
    public void Folder_OnBothSides_NoConflict_NoIcon()
    {
        Assert.Null(CompareStateIcon.For(Folder(File(CompareState.LeftNewer), File(CompareState.LeftOnly), File(CompareState.Equal))));
    }

    [Fact]
    public void Folder_Empty_NoIcon()
    {
        Assert.Null(CompareStateIcon.For(Folder()));
    }

    // ------------------------------------------------------------------ Bidirectional: what changed since the last run

    [Theory]
    [InlineData(CompareState.LeftOnly, ChangedSides.Right, "×", CompareStateKind.Missing, "Supprimé de la destination depuis la dernière exécution")]
    [InlineData(CompareState.RightOnly, ChangedSides.Left, "×", CompareStateKind.Missing, "Supprimé de la source depuis la dernière exécution")]
    [InlineData(CompareState.LeftOnly, ChangedSides.Both, "⚠", CompareStateKind.Conflict, "Modifié dans la source, supprimé de la destination depuis la dernière exécution")]
    [InlineData(CompareState.RightOnly, ChangedSides.Both, "⚠", CompareStateKind.Conflict, "Modifié dans la destination, supprimé de la source depuis la dernière exécution")]
    [InlineData(CompareState.RightNewer, ChangedSides.Left, "≠", CompareStateKind.Modified, "Modifié dans la source depuis la dernière exécution")]
    [InlineData(CompareState.LeftNewer, ChangedSides.Right, "≠", CompareStateKind.Modified, "Modifié dans la destination depuis la dernière exécution")]
    [InlineData(CompareState.Conflict, ChangedSides.Both, "⚠", CompareStateKind.Conflict, "Modifié des deux côtés depuis la dernière exécution : rclone gardera les deux versions (.conflict1 et .conflict2)")]
    public void Bisync_WhatChangedSinceTheLastRun(CompareState state, ChangedSides changed, string glyph, CompareStateKind kind, string tip)
    {
        var file = File(state);
        file.Changed = changed;

        Assert.Equal(new CompareStateIcon(glyph, kind, tip), CompareStateIcon.For(file));
    }

    [Theory]
    [InlineData(CompareState.LeftOnly, ChangedSides.Left)]
    [InlineData(CompareState.RightOnly, ChangedSides.None)]
    public void Bisync_NewOrNothingChanged_TheStateSaysIt(CompareState state, ChangedSides changed)
    {
        var file = File(state);
        file.Changed = changed;

        Assert.Equal(CompareStateIcon.Description(state), CompareStateIcon.For(file)!.Tip);
    }

    [Fact]
    public void Bisync_EmptyFolderDeletedOnOneSide()
    {
        var folder = new CompareEntry { Name = "vide", IsFolder = true, ListedOnLeft = true, State = CompareState.LeftOnly, Changed = ChangedSides.Right };

        Assert.Equal("×", CompareStateIcon.For(folder)!.Glyph);
    }
}
