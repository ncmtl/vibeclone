using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

public class JobFormTests
{
    [Theory]
    [InlineData(CompareMode.SizeAndDate, 0)]
    [InlineData(CompareMode.Checksum, 1)]
    [InlineData(CompareMode.SizeOnly, 2)]
    public void Compare_IndexRoundTrip(CompareMode mode, int index)
    {
        Assert.Equal(index, JobForm.CompareToIndex(mode));
        Assert.Equal(mode, JobForm.IndexToCompare(index));
    }

    [Theory]
    [InlineData(DeletionMode.Delete, 0)]
    [InlineData(DeletionMode.MoveToBackupDir, 1)]
    public void Deletion_IndexRoundTrip(DeletionMode mode, int index)
    {
        Assert.Equal(index, JobForm.DeletionToIndex(mode));
        Assert.Equal(mode, JobForm.IndexToDeletion(index));
    }

    [Theory]
    [InlineData(-1)]   // no selection
    [InlineData(99)]
    public void IndexOutOfRange_GivesFirstItem(int index)
    {
        Assert.Equal(CompareMode.SizeAndDate, JobForm.IndexToCompare(index));
        Assert.Equal(DeletionMode.Delete, JobForm.IndexToDeletion(index));
    }

    [Fact]
    public void UnknownEnumValue_GivesFirstIndex()
    {
        Assert.Equal(0, JobForm.CompareToIndex((CompareMode)42));
        Assert.Equal(0, JobForm.DeletionToIndex((DeletionMode)42));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\r\n ")]
    public void TextToRules_Empty(string? text)
    {
        Assert.Empty(JobForm.TextToRules(text));
    }

    [Fact]
    public void TextToRules_OneRulePerLine_TrimmedAndWithoutEmptyLines()
    {
        Assert.Equal(["*.jpg", "*.heic", "/Mes fichiers/**"], JobForm.TextToRules("*.jpg\n\n  *.heic  \r\n/Mes fichiers/**\n"));
    }

    [Fact]
    public void RulesToText_OneRulePerLine()
    {
        Assert.Equal("*.jpg\n*.heic", JobForm.RulesToText(["*.jpg", "*.heic"]));
        Assert.Equal("", JobForm.RulesToText([]));
    }

    [Theory]
    [InlineData("Cache")]
    [InlineData("/Cache")]
    [InlineData("Projets/Cache")]
    [InlineData("**/Cache")]
    [InlineData(".git")]
    [InlineData("Mes photos")]
    public void FolderRulesWarning_PlainName_SaysWhatToWrite(string rule)
    {
        Assert.Equal($"« {rule} » n'exclut que les fichiers de ce nom. Pour un dossier, écrivez {rule}/**", JobForm.FolderRulesWarning([rule]));
    }

    [Theory]
    [InlineData("Cache/**")]
    [InlineData("Cache/")]
    [InlineData("*.tmp")]
    [InlineData("Cache*")]
    [InlineData("photo.jpg")]
    [InlineData("{bin,obj}")]
    [InlineData("**")]
    public void FolderRulesWarning_OtherRules_None(string rule)
    {
        Assert.Null(JobForm.FolderRulesWarning([rule]));
    }

    [Fact]
    public void FolderRulesWarning_Several_AllNamedOnce()
    {
        Assert.Equal("« bin », « obj » n'excluent que les fichiers de ces noms. Pour des dossiers, ajoutez /** (ex. bin/**)",
            JobForm.FolderRulesWarning(["bin", "*.tmp", "obj", "bin"]));
        Assert.Null(JobForm.FolderRulesWarning([]));
    }

    [Theory]
    [InlineData(@" C:\Mes photos", @"C:\Mes photos")]
    [InlineData(@"C:\Mes photos ", @"C:\Mes photos")]
    [InlineData("\tnas:mes sauvegardes \r\n", "nas:mes sauvegardes")]
    [InlineData(@"C:\Mes photos", @"C:\Mes photos")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void TextToPath_SpacesAroundRemoved_SpacesInsideKept(string? text, string path)
    {
        Assert.Equal(path, JobForm.TextToPath(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void DescribeLocation_Empty_AsksForAPath(string? path)
    {
        Assert.Equal("Choisissez un dossier local ou un remote rclone", JobForm.DescribeLocation(path));
    }

    [Theory]
    [InlineData(@"C:\Users\alice\Documents")]
    [InlineData(@"\nas\partage")]
    [InlineData("/home/alice")]
    [InlineData("Documents")]
    public void DescribeLocation_LocalFolder(string path)
    {
        Assert.Equal("Dossier local", JobForm.DescribeLocation(path));
    }

    [Theory]
    [InlineData("nas:sauvegardes/poste", "nas")]
    [InlineData("gdrive:", "gdrive")]
    [InlineData("s3-backup:bucket/dossier", "s3-backup")]
    public void DescribeLocation_Remote_NamesIt(string path, string remote)
    {
        Assert.Equal($"Remote rclone « {remote} »", JobForm.DescribeLocation(path));
    }
}
