using VibeClone.Services.Logs;

namespace VibeClone.Tests.Services.Logs;

/// <summary>RunLogFile: the log file of a run, in a temporary logs folder.</summary>
public sealed class RunLogFileTests : IDisposable
{
    private static readonly Guid JobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTime Started = new(2026, 12, 12, 14, 5, 30);

    private readonly string _logs = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"), "logs");

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_logs)!;
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    /// <summary>The file's content, read while it may still be open for writing.</summary>
    private static string Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Create_InTheJobsFolder_NamedAfterTheStart_FoldersCreated()
    {
        using var file = RunLogFile.Create(_logs, JobId, Started);

        Assert.Equal(Path.Combine(_logs, "11111111-2222-3333-4444-555555555555", "2026-12-12_14-05-30.log"), file.Path);
        Assert.True(File.Exists(file.Path));
        Assert.Null(file.Error);
        Assert.Equal(Path.Combine(_logs, JobId.ToString()), RunLogFile.JobFolder(_logs, JobId));
    }

    [Fact]
    public void Create_RunStartedInTheSameSecond_NumberAdded()
    {
        using var first = RunLogFile.Create(_logs, JobId, Started);
        using var second = RunLogFile.Create(_logs, JobId, Started);
        using var third = RunLogFile.Create(_logs, JobId, Started);

        Assert.EndsWith("2026-12-12_14-05-30 (2).log", second.Path);
        Assert.EndsWith("2026-12-12_14-05-30 (3).log", third.Path);
    }

    [Fact]
    public void Write_OnlyWhatTheLogGained_ReadableWhileTheRunGoes()
    {
        using var file = RunLogFile.Create(_logs, JobId, Started);

        Assert.Null(file.Write("ligne 1\n"));
        Assert.Equal("ligne 1\n", Read(file.Path));
        Assert.Null(file.Write("ligne 1\nligne 2\n"));
        Assert.Null(file.Write("ligne 1\nligne 2\n"));

        Assert.Equal("ligne 1\nligne 2\n", Read(file.Path));
    }

    [Fact]
    public void WriteFromALength_AsksOnlyForWhatIsNotInTheFileYet()
    {
        using var file = RunLogFile.Create(_logs, JobId, Started);
        var log = "ligne 1\n";
        var asked = new List<int>();
        string From(int start)
        {
            asked.Add(start);
            return log[start..];
        }

        Assert.Null(file.Write(log.Length, From));
        log += "ligne 2\n";
        Assert.Null(file.Write(log.Length, From));
        Assert.Null(file.Write(log.Length, From));   // nothing new: not asked

        Assert.Equal([0, 8], asked);
        Assert.Equal("ligne 1\nligne 2\n", Read(file.Path));
    }

    [Fact]
    public void Write_EmptyLog_Nothing()
    {
        using var file = RunLogFile.Create(_logs, JobId, Started);

        file.Write("");

        Assert.Equal("", Read(file.Path));
    }

    [Fact]
    public void Write_Utf8WithoutBom()
    {
        var file = RunLogFile.Create(_logs, JobId, Started);

        file.Write("été/ç a.txt: Copied (new)\n");
        file.Dispose();

        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("été/ç a.txt: Copied (new)\n"), File.ReadAllBytes(file.Path));
    }

    [Fact]
    public void Dispose_FileClosed_TwiceFine()
    {
        var file = RunLogFile.Create(_logs, JobId, Started);
        file.Write("a\n");

        file.Dispose();
        file.Dispose();

        File.Delete(file.Path); // no longer open
        file.Write("a\nb\n"); // closed: nothing written, no error
        Assert.False(File.Exists(file.Path));
    }

    [Fact]
    public void Create_LogsFolderIsAFile_Error_NothingWritten()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_logs)!);
        File.WriteAllText(_logs, "pas un dossier");

        using var file = RunLogFile.Create(_logs, JobId, Started);

        // The error, returned by the first write only (the caller says it once)
        Assert.NotNull(file.Error);
        Assert.Equal(file.Error, file.Write("ligne\n"));
        Assert.Null(file.Write("ligne\nautre\n"));
        Assert.Null(file.Write("ligne\nautre\n"));
        Assert.NotNull(file.Error);
        Assert.Equal(Path.Combine(_logs, JobId.ToString(), "2026-12-12_14-05-30.log"), file.Path);
        Assert.Equal("pas un dossier", File.ReadAllText(_logs));
    }

    // ------------------------------------------------------------------ Read

    [Fact]
    public void Read_TheFilesText_EvenWhileItIsWritten()
    {
        using var file = RunLogFile.Create(_logs, JobId, Started);
        file.Write("ligne 1\nligne é\n");

        var read = RunLogFile.Read(file.Path);

        Assert.Equal("ligne 1\nligne é\n", read.Text);
        Assert.Null(read.Error);
        Assert.False(read.Missing);
    }

    [Fact]
    public void Read_FileDeleted_Missing()
    {
        var read = RunLogFile.Read(Path.Combine(_logs, JobId.ToString(), "absent.log"));

        Assert.True(read.Missing);
        Assert.Null(read.Text);
        Assert.Null(read.Error);
    }

    [Fact]
    public void Read_PathIsAFolder_Error()
    {
        Directory.CreateDirectory(_logs);

        var read = RunLogFile.Read(_logs);

        Assert.Null(read.Text);
        Assert.NotNull(read.Error);
        Assert.False(read.Missing);
    }
}
