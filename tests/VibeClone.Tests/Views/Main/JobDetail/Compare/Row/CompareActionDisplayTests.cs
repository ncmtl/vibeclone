using Avalonia.Media;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

public class CompareActionDisplayTests
{
    private static CompareEntry File(CompareState state, SyncAction action, SyncAction? defaultAction = null) => new()
    {
        Name = "f.txt", State = state, Action = action, DefaultAction = defaultAction ?? action,
        LeftSize = state == CompareState.RightOnly ? null : 1,
        RightSize = state == CompareState.LeftOnly ? null : 1,
    };

    [Theory]
    [InlineData(SyncAction.CopyToRight, "Copier vers la destination  →")]
    [InlineData(SyncAction.CopyToLeft, "←  Copier vers la source")]
    [InlineData(SyncAction.DeleteLeft, "Supprimer de la source")]
    [InlineData(SyncAction.DeleteRight, "Supprimer de la destination")]
    [InlineData(SyncAction.Skip, "Ignorer pour ce run")]
    [InlineData(SyncAction.None, "Ne rien faire")]
    public void LongLabel_EveryAction(SyncAction action, string expected)
    {
        Assert.Equal(expected, CompareActionDisplay.LongLabel(action));
    }

    [Fact]
    public void ActionColor_GreenToDestination_BlueToSource_RedDeletes_GreyOtherwise()
    {
        Assert.Equal(CompareActionDisplay.CopyToRightColor, CompareActionDisplay.ActionColor(SyncAction.CopyToRight));
        Assert.Equal(CompareActionDisplay.CopyToLeftColor, CompareActionDisplay.ActionColor(SyncAction.CopyToLeft));
        Assert.Equal(CompareActionDisplay.DeleteColor, CompareActionDisplay.ActionColor(SyncAction.DeleteLeft));
        Assert.Equal(CompareActionDisplay.DeleteColor, CompareActionDisplay.ActionColor(SyncAction.DeleteRight));
        Assert.Equal(CompareActionDisplay.NeutralColor, CompareActionDisplay.ActionColor(SyncAction.Skip));
        Assert.Equal(CompareActionDisplay.NeutralColor, CompareActionDisplay.ActionColor(SyncAction.None));
    }

    [Fact]
    public void Directions_LeftSkipRight()
    {
        Assert.Equal([ActionDirection.ToLeft, ActionDirection.Skip, ActionDirection.ToRight], CompareActionDisplay.Directions);
        Assert.Equal(["←", "○", "→"], CompareActionDisplay.Directions.Select(CompareActionDisplay.ButtonGlyph));
    }

    [Fact]
    public void ButtonColor_AllAgree_TheirColor()
    {
        Assert.Equal(CompareActionDisplay.DeleteColor, CompareActionDisplay.ButtonColor([SyncAction.DeleteRight, SyncAction.DeleteRight]));
        Assert.Equal(CompareActionDisplay.CopyToRightColor, CompareActionDisplay.ButtonColor([SyncAction.CopyToRight]));
    }

    [Fact]
    public void ButtonColor_CopiesAndDeletes_CopyColor()
    {
        Assert.Equal(CompareActionDisplay.CopyToRightColor,
            CompareActionDisplay.ButtonColor([SyncAction.DeleteRight, SyncAction.CopyToRight, SyncAction.DeleteRight]));
        Assert.Equal(CompareActionDisplay.CopyToLeftColor,
            CompareActionDisplay.ButtonColor([SyncAction.CopyToLeft, SyncAction.DeleteLeft]));
    }

    [Fact]
    public void FileButtonTip_LabelThenState()
    {
        var file = File(CompareState.LeftOnly, SyncAction.CopyToRight);

        Assert.Equal("Copier vers la destination  →\nPrésent uniquement dans la source",
            CompareActionDisplay.FileButtonTip(file, SyncAction.CopyToRight, isSelected: true));
    }

    [Fact]
    public void FileButtonTip_SelectedAndChanged_GivesTheDefault()
    {
        var file = File(CompareState.LeftOnly, SyncAction.Skip, defaultAction: SyncAction.CopyToRight);

        var tip = CompareActionDisplay.FileButtonTip(file, SyncAction.Skip, isSelected: true);

        Assert.EndsWith("\nModifié pour ce run (par défaut : copier vers la destination  →) — clic droit pour rétablir", tip);
    }

    [Fact]
    public void FileButtonTip_NotSelected_NoDefault()
    {
        var file = File(CompareState.LeftOnly, SyncAction.Skip, defaultAction: SyncAction.CopyToRight);

        Assert.DoesNotContain("par défaut", CompareActionDisplay.FileButtonTip(file, SyncAction.CopyToRight, isSelected: false));
    }

    [Fact]
    public void FolderButtonTip_TitleThenCountPerAction()
    {
        var tip = CompareActionDisplay.FolderButtonTip(ActionDirection.ToRight,
            [SyncAction.CopyToRight, SyncAction.DeleteRight, SyncAction.CopyToRight]);

        Assert.Equal("Rendre la destination identique à la source  →\n2 × copier vers la destination\n1 × supprimer de la destination", tip);
    }

    [Fact]
    public void FolderButtonTip_TitlePerDirection()
    {
        Assert.StartsWith("←  Rendre la source identique à la destination\n",
            CompareActionDisplay.FolderButtonTip(ActionDirection.ToLeft, [SyncAction.CopyToLeft]));
        Assert.Equal("Ignorer tout le dossier pour ce run\n3 × ignorer pour ce run",
            CompareActionDisplay.FolderButtonTip(ActionDirection.Skip, [SyncAction.Skip, SyncAction.Skip, SyncAction.Skip]));
    }

    [Fact]
    public void DoneTip_File_WhatWasDone()
    {
        Assert.Equal("Copié vers la destination par l'exécution", CompareActionDisplay.DoneTip(new CompareEntry { Done = SyncAction.CopyToRight }));
        Assert.Equal("Copié vers la source par l'exécution", CompareActionDisplay.DoneTip(new CompareEntry { Done = SyncAction.CopyToLeft }));
        Assert.Equal("Supprimé de la source par l'exécution", CompareActionDisplay.DoneTip(new CompareEntry { Done = SyncAction.DeleteLeft }));
        Assert.Equal("Supprimé de la destination par l'exécution", CompareActionDisplay.DoneTip(new CompareEntry { Done = SyncAction.DeleteRight }));
    }

    [Fact]
    public void DoneTip_Folder_NumberOfFilesDone()
    {
        var folder = new CompareEntry { IsFolder = true };
        folder.Children.Add(new CompareEntry { Parent = folder, Done = SyncAction.CopyToRight });
        Assert.Equal("1 fichier du dossier traité par l'exécution", CompareActionDisplay.DoneTip(folder));

        folder.Children.Add(new CompareEntry { Parent = folder, Done = SyncAction.DeleteRight });
        folder.Children.Add(new CompareEntry { Parent = folder });
        Assert.Equal("2 fichiers du dossier traités par l'exécution", CompareActionDisplay.DoneTip(folder));
    }

    [Fact]
    public void ResetMenuHeader_FileOrFolder()
    {
        Assert.Equal("Rétablir l'action par défaut", CompareActionDisplay.ResetMenuHeader(isFolder: false));
        Assert.Equal("Rétablir les actions par défaut du dossier", CompareActionDisplay.ResetMenuHeader(isFolder: true));
    }

    [Fact]
    public void RowTint_Folder_Grey()
    {
        Assert.Equal(CompareActionDisplay.FolderTint, CompareActionDisplay.RowTint(new CompareEntry { IsFolder = true }));
    }

    [Fact]
    public void RowTint_EqualFile_None()
    {
        Assert.Null(CompareActionDisplay.RowTint(File(CompareState.Equal, SyncAction.None)));
    }

    [Fact]
    public void RowTint_FileDoneByARun_None()
    {
        var file = File(CompareState.LeftOnly, SyncAction.CopyToRight);
        file.Done = SyncAction.CopyToRight;

        Assert.Null(CompareActionDisplay.RowTint(file));
    }

    [Fact]
    public void RowTint_ChangedFile_ActionColorTranslucent()
    {
        var tint = CompareActionDisplay.RowTint(File(CompareState.RightOnly, SyncAction.DeleteRight));

        var red = CompareActionDisplay.DeleteColor;
        Assert.Equal(Color.FromArgb(CompareActionDisplay.TintAlpha, red.R, red.G, red.B), tint);
    }

    [Theory]
    [InlineData(630_000_000, 1_400_000_000, "Transfert en cours : 45 % (630,0 Mo sur 1,4 Go)")]
    [InlineData(0, 2_000_000, "Transfert en cours : 0 % (0 o sur 2,0 Mo)")]
    public void TransferTip_PercentAndSizes(long done, long total, string expected)
    {
        Assert.Equal(expected, CompareActionDisplay.TransferTip(new CompareTransfer(done, total, SyncAction.CopyToRight, 1)));
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight, CompareSide.Right)]
    [InlineData(SyncAction.CopyToLeft, CompareSide.Left)]
    public void TransferSide_TheSideWrittenTo(SyncAction action, CompareSide expected)
    {
        Assert.Equal(expected, CompareActionDisplay.TransferSide(action));
    }

    // ------------------------------------------------------------------ Empty folders

    private static CompareEntry EmptyFolder(bool left, SyncAction action, SyncAction? defaultAction = null) => new()
    {
        Name = "vide", IsFolder = true, ListedOnLeft = left, ListedOnRight = !left,
        State = left ? CompareState.LeftOnly : CompareState.RightOnly, Action = action, DefaultAction = defaultAction ?? action,
    };

    [Theory]
    [InlineData(SyncAction.CopyToRight, "Créer dans la destination  →")]
    [InlineData(SyncAction.CopyToLeft, "←  Créer dans la source")]
    [InlineData(SyncAction.DeleteRight, "Supprimer de la destination")]
    [InlineData(SyncAction.Skip, "Ignorer pour ce run")]
    public void LongLabel_Folder_CopyCreatesIt(SyncAction action, string expected)
    {
        Assert.Equal(expected, CompareActionDisplay.LongLabel(action, folder: true));
        Assert.Equal(CompareActionDisplay.LongLabel(action), CompareActionDisplay.LongLabel(action, folder: false));
    }

    [Fact]
    public void FileButtonTip_EmptyFolder_CreateThenFolderState()
    {
        var folder = EmptyFolder(left: true, SyncAction.CopyToRight);

        Assert.Equal("Créer dans la destination  →\nDossier présent uniquement dans la source",
            CompareActionDisplay.FileButtonTip(folder, SyncAction.CopyToRight, isSelected: true));
    }

    [Fact]
    public void FileButtonTip_EmptyFolderChanged_GivesTheDefault()
    {
        var folder = EmptyFolder(left: true, SyncAction.Skip, defaultAction: SyncAction.CopyToRight);

        Assert.EndsWith("(par défaut : créer dans la destination  →) — clic droit pour rétablir",
            CompareActionDisplay.FileButtonTip(folder, SyncAction.Skip, isSelected: true));
    }

    [Fact]
    public void DoneTip_EmptyFolder_CreatedOrDeleted()
    {
        Assert.Equal("Créé dans la destination par l'exécution",
            CompareActionDisplay.DoneTip(new CompareEntry { IsFolder = true, Done = SyncAction.CopyToRight }));
        Assert.Equal("Créé dans la source par l'exécution",
            CompareActionDisplay.DoneTip(new CompareEntry { IsFolder = true, Done = SyncAction.CopyToLeft }));
        Assert.Equal("Supprimé de la destination par l'exécution",
            CompareActionDisplay.DoneTip(new CompareEntry { IsFolder = true, Done = SyncAction.DeleteRight }));
    }
}
