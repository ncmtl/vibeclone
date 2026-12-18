using VibeClone.Services.Logs;

namespace VibeClone.Tests.Services.Logs;

/// <summary>LogCleanup: only the most recent log files of a job stay, in a temporary logs folder.</summary>
public sealed class LogCleanupTests : IDisposable
{
    private static readonly Guid JobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid OtherJob = Guid.Parse("99999999-2222-3333-4444-555555555555");
    private static readonly DateTime T0 = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly string _logs = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"), "logs");

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_logs)!;
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    /// <summary>Writes a file in the job's folder, last written <paramref name="hoursAfterT0"/> hours after T0.</summary>
    private string Write(string name, int hoursAfterT0, Guid? job = null)
    {
        var folder = RunLogFile.JobFolder(_logs, job ?? JobId);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "journal");
        File.SetLastWriteTimeUtc(path, T0.AddHours(hoursAfterT0));
        return path;
    }

    private List<string> Left(Guid? job = null) =>
        Directory.GetFiles(RunLogFile.JobFolder(_logs, job ?? JobId)).Select(Path.GetFileName).Order().ToList()!;

    [Fact]
    public void KeepLatest_OldestDeleted()
    {
        for (var i = 1; i <= 5; i++) Write($"2026-12-0{i}_10-00-00.log", i);

        var deleted = LogCleanup.KeepLatest(_logs, JobId, 3);

        Assert.Equal(["2026-12-03_10-00-00.log", "2026-12-04_10-00-00.log", "2026-12-05_10-00-00.log"], Left());
        Assert.Equal(2, deleted.Count);
        Assert.All(deleted, path => Assert.False(File.Exists(path)));
    }

    [Fact]
    public void KeepLatest_ByLastWriteTime_NotByName()
    {
        Write("b.log", 1);
        Write("a.log", 2);

        LogCleanup.KeepLatest(_logs, JobId, 1);

        Assert.Equal(["a.log"], Left());
    }

    [Fact]
    public void KeepLatest_SameTime_TheLastNameKept()
    {
        Write("2026-12-01_10-00-00.log", 1);
        Write("2026-12-02_10-00-00.log", 1);

        LogCleanup.KeepLatest(_logs, JobId, 1);

        Assert.Equal(["2026-12-02_10-00-00.log"], Left());
    }

    [Fact]
    public void KeepLatest_FewerFilesThanKept_NothingDeleted()
    {
        Write("a.log", 1);
        Write("b.log", 2);

        Assert.Empty(LogCleanup.KeepLatest(_logs, JobId, 3));
        Assert.Equal(2, Left().Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void KeepLatest_ZeroOrLess_AllKept(int keep)
    {
        Write("a.log", 1);
        Write("b.log", 2);

        Assert.Empty(LogCleanup.KeepLatest(_logs, JobId, keep));
        Assert.Equal(2, Left().Count);
    }

    [Fact]
    public void KeepLatest_OnlyLogFiles_OthersUntouched()
    {
        Write("notes.txt", 0);
        Write("a.log", 1);
        Write("b.log", 2);

        LogCleanup.KeepLatest(_logs, JobId, 1);

        Assert.Equal(["b.log", "notes.txt"], Left());
    }

    [Fact]
    public void KeepLatest_OtherJobsUntouched()
    {
        Write("a.log", 1);
        Write("b.log", 2);
        Write("a.log", 1, OtherJob);
        Write("b.log", 2, OtherJob);

        LogCleanup.KeepLatest(_logs, JobId, 1);

        Assert.Equal(["b.log"], Left());
        Assert.Equal(["a.log", "b.log"], Left(OtherJob));
    }

    [Fact]
    public void KeepLatest_NoFolder_Nothing()
    {
        Assert.Empty(LogCleanup.KeepLatest(_logs, JobId, 1));
    }

    [Fact]
    public void KeepLatest_FileInUse_StaysAndOthersDeleted()
    {
        var open = Write("a.log", 1);
        Write("b.log", 2);
        Write("c.log", 3);

        using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var deleted = LogCleanup.KeepLatest(_logs, JobId, 1);

            Assert.Equal([Path.Combine(RunLogFile.JobFolder(_logs, JobId), "b.log")], deleted);
        }
        Assert.Equal(["a.log", "c.log"], Left());
    }
}
