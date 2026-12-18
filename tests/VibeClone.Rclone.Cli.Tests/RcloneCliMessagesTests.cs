namespace VibeClone.Rclone.Cli.Tests;

public class RcloneCliMessagesTests
{
    [Theory]
    [InlineData("2026/12/10 14:05:30 ERROR : photo.jpg: permission denied", "photo.jpg: permission denied")]
    [InlineData("2026/12/10 14:05:30 ERROR : : error reading source root directory: directory not found",
        ": error reading source root directory: directory not found")]
    [InlineData("2026/12/10 14:05:30 CRITICAL: Failed to create file system: didn't find section in config file",
        "Failed to create file system: didn't find section in config file")]
    [InlineData("2026/12/10 14:05:30 Failed to sync: directory not found", "Failed to sync: directory not found")]
    [InlineData("2026/12/10 14:05:30 NOTICE: Failed to copy: directory not found", "Failed to copy: directory not found")] // rclone 1.76
    public void ErrorMessage_ErrorLines(string line, string expected)
    {
        Assert.Equal(expected, RcloneCliMessages.ErrorMessage(line));
    }

    [Theory]
    [InlineData("2026/12/10 14:05:30 INFO  : photo.jpg: Copied (new)")]
    [InlineData("2026/12/10 14:05:30 NOTICE: photo.jpg: Skipped copy as --dry-run is set")]
    [InlineData("Transferred:   1.2 GiB / 1.4 GiB, 85%")]
    [InlineData("ERROR : no date")]
    [InlineData("")]
    public void ErrorMessage_OtherLines_Null(string line)
    {
        Assert.Null(RcloneCliMessages.ErrorMessage(line));
    }

    [Fact]
    public void Texts()
    {
        Assert.Equal("rclone s'est terminé avec le code d'erreur 3.", RcloneCliMessages.ExitCode(3));
        Assert.Equal("rclone n'a pas pu être lancé : accès refusé", RcloneCliMessages.StartFailed("accès refusé"));
    }

    [Theory]
    [InlineData("2026/12/12 11:15:40 INFO  : a.txt: Copied (new)", "a.txt")]
    [InlineData("2026/12/12 11:15:40 INFO  : sub/é t.txt: Copied (replaced existing)", "sub/é t.txt")]
    [InlineData("2026/12/12 11:15:40 INFO  : a.txt: Deleted", "a.txt")]
    [InlineData("2026/12/12 11:16:11 INFO  : a.txt: Moved (server-side)", "a.txt")]
    [InlineData("2026/12/12 11:16:11 INFO  : vide: Made directory with metadata (mtime=2026-12-12 11:16:11.123 +0100 CET)", "vide")]
    [InlineData("2026/12/12 11:16:11 INFO  : a/b: Made directory", "a/b")]
    [InlineData("2026/12/12 11:16:11 INFO  : ancien: Removing directory", "ancien")]
    [InlineData("2026/12/12 11:15:40 INFO  : notes: 2026.txt: Copied (new)", "notes: 2026.txt")]
    public void ProcessedFile_FileLines(string line, string expected)
    {
        Assert.Equal(expected, RcloneCliMessages.ProcessedFile(line));
    }

    [Theory]
    [InlineData("2026/12/12 11:15:40 INFO  : sub: Set directory modification time (using DirSetModTime)")]
    [InlineData("2026/12/12 11:15:40 ERROR : a.txt: Failed to copy: permission denied")]
    [InlineData("2026/12/12 11:15:40 NOTICE: a.txt: Skipped copy as --dry-run is set (size 4)")]
    [InlineData("Transferred:            2 / 2, 100%")]
    public void ProcessedFile_OtherLines_Null(string line)
    {
        Assert.Null(RcloneCliMessages.ProcessedFile(line));
    }

    [Fact]
    public void LastError_TheLastErrorLine()
    {
        Assert.Equal("b: disk full", RcloneCliMessages.LastError(
            ["2026/12/10 14:05:30 ERROR : a: permission denied", "2026/12/10 14:05:31 ERROR : b: disk full", "2026/12/10 14:05:32 INFO  : c: Copied (new)"]));
        Assert.Null(RcloneCliMessages.LastError(["2026/12/10 14:05:32 INFO  : c: Copied (new)"]));
    }
}
