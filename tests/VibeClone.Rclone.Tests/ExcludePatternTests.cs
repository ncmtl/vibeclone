using VibeClone.Rclone;

namespace VibeClone.Rclone.Tests;

public class ExcludePatternTests
{
    // ------------------------------------------------------------------ For

    [Fact]
    public void For_File_ItselfItsNameItsExtension()
    {
        Assert.Equal(
            [
                new ExcludePattern(ExcludeKind.File, "Photos/2026/img.jpg"),
                new ExcludePattern(ExcludeKind.FileName, "img.jpg"),
                new ExcludePattern(ExcludeKind.Extension, "jpg"),
            ],
            ExcludePattern.For("Photos/2026/img.jpg"));
    }

    [Fact]
    public void For_FileAtTheRoot()
    {
        Assert.Equal(new ExcludePattern(ExcludeKind.File, "CV.pdf"), ExcludePattern.For("CV.pdf")[0]);
    }

    [Fact]
    public void For_SeveralDots_LastExtension()
    {
        Assert.Equal(new ExcludePattern(ExcludeKind.Extension, "gz"), ExcludePattern.For("archive.tar.gz")[2]);
    }

    [Theory]
    [InlineData(".gitignore")]
    [InlineData("Makefile")]
    [InlineData("bizarre.")]
    public void For_NoExtension_NoExtensionPattern(string name)
    {
        Assert.DoesNotContain(ExcludePattern.For("src/" + name), p => p.Kind == ExcludeKind.Extension);
        Assert.Equal(2, ExcludePattern.For("src/" + name).Count);
    }

    [Fact]
    public void For_Folder_ItselfItsName()
    {
        Assert.Equal(
            [new ExcludePattern(ExcludeKind.Folder, "Projet/node_modules"), new ExcludePattern(ExcludeKind.FolderName, "node_modules")],
            ExcludePattern.For("Projet/node_modules/"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    public void For_EmptyPath_Nothing(string path)
    {
        Assert.Empty(ExcludePattern.For(path));
    }

    // ------------------------------------------------------------------ Rule

    [Theory]
    [InlineData(ExcludeKind.File, "Photos/img.jpg", "/Photos/img.jpg")]
    [InlineData(ExcludeKind.FileName, "Thumbs.db", "Thumbs.db")]
    [InlineData(ExcludeKind.Extension, "jpg", "*.jpg")]
    [InlineData(ExcludeKind.Folder, "Projet/node_modules", "/Projet/node_modules/**")]
    [InlineData(ExcludeKind.FolderName, "node_modules", "node_modules/**")]
    public void Rule_RcloneFilterSyntax(ExcludeKind kind, string value, string rule)
    {
        Assert.Equal(rule, new ExcludePattern(kind, value).Rule);
    }

    [Fact]
    public void Rule_PatternCharactersMadePlain()
    {
        Assert.Equal(@"/Docs \[v2\]/a\*b\?\{c\}\\d.txt", new ExcludePattern(ExcludeKind.File, @"Docs [v2]/a*b?{c}\d.txt").Rule);
        Assert.Equal(@"Copie \[1\]/**", new ExcludePattern(ExcludeKind.FolderName, "Copie [1]").Rule);
    }

    // ------------------------------------------------------------------ Excludes

    [Theory]
    [InlineData("Photos/img.jpg", true)]
    [InlineData("img.jpg", false)]
    [InlineData("Autres/Photos/img.jpg", false)]
    [InlineData("Photos/img.jpg.bak", false)]
    [InlineData("Photos/IMG.JPG", false)]
    [InlineData("Photos/", false)]
    public void Excludes_File_ThatPathOnly(string path, bool excluded)
    {
        Assert.Equal(excluded, new ExcludePattern(ExcludeKind.File, "Photos/img.jpg").Excludes(path));
    }

    [Theory]
    [InlineData("Thumbs.db", true)]
    [InlineData("a/b/Thumbs.db", true)]
    [InlineData("a/thumbs.db", false)]
    [InlineData("a/Thumbs.db.old", false)]
    [InlineData("Thumbs.db/", false)]
    [InlineData("Thumbs.db/x.txt", false)]
    public void Excludes_FileName_AnyFolder(string path, bool excluded)
    {
        Assert.Equal(excluded, new ExcludePattern(ExcludeKind.FileName, "Thumbs.db").Excludes(path));
    }

    [Theory]
    [InlineData("a.jpg", true)]
    [InlineData("x/y/photo.jpg", true)]
    [InlineData(".jpg", true)]
    [InlineData("photo.JPG", false)]
    [InlineData("photo.jpeg", false)]
    [InlineData("album.jpg/", false)]
    [InlineData("album.jpg/notes.txt", false)]
    public void Excludes_Extension_AnyFolder_CaseCounts(string path, bool excluded)
    {
        Assert.Equal(excluded, new ExcludePattern(ExcludeKind.Extension, "jpg").Excludes(path));
    }

    [Theory]
    [InlineData("Projet/node_modules/", true)]
    [InlineData("Projet/node_modules/lib/", true)]
    [InlineData("Projet/node_modules/lib/index.js", true)]
    [InlineData("Projet/node_modules2/index.js", false)]
    [InlineData("Projet/", false)]
    [InlineData("node_modules/index.js", false)]
    [InlineData("Autre/Projet/node_modules/index.js", false)]
    public void Excludes_Folder_ItAndEverythingInIt(string path, bool excluded)
    {
        Assert.Equal(excluded, new ExcludePattern(ExcludeKind.Folder, "Projet/node_modules").Excludes(path));
    }

    [Theory]
    [InlineData("node_modules/", true)]
    [InlineData("a/node_modules/", true)]
    [InlineData("a/node_modules/b/c.js", true)]
    [InlineData("node_modules/c.js", true)]
    [InlineData("a/node_modules", false)]
    [InlineData("a/node_modules.txt", false)]
    [InlineData("a/my_node_modules/c.js", false)]
    public void Excludes_FolderName_AnyFolder_NotAFileOfThatName(string path, bool excluded)
    {
        Assert.Equal(excluded, new ExcludePattern(ExcludeKind.FolderName, "node_modules").Excludes(path));
    }

    [Fact]
    public void Excludes_EmptyPath_False()
    {
        Assert.False(new ExcludePattern(ExcludeKind.FolderName, "x").Excludes(""));
    }
}
