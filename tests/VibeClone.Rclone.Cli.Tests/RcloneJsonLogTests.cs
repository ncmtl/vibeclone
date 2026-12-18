using VibeClone.Rclone;
using VibeClone.Rclone.Cli;

namespace VibeClone.Rclone.Cli.Tests;

/// <summary>RcloneJsonLog: the lines rclone writes with "--use-json-log" (samples from rclone 1.76).</summary>
public sealed class RcloneJsonLogTests
{
    private const string CopiedLine =
        """{"time":"2026-12-12T12:47:55.0189816-05:00","level":"info","msg":"Copied (new)","size":3000000,"object":"sous/gros 1.bin","objectType":"*local.Object","source":"operations/copy.go:387"}""";

    private const string NoticeLine =
        """{"time":"2026-12-12T12:48:06.1242179-05:00","level":"notice","msg":"Failed to copy: directory not found","source":"cmd/cmd.go:334"}""";

    private const string ErrorLine =
        """{"time":"2026-12-12T12:48:06.12369-05:00","level":"error","msg":"error reading source root directory: directory not found","object":"Local file system at //?/C:/src","objectType":"*local.Fs","source":"march/march.go:568"}""";

    private const string StatsLine =
        """{"time":"2026-12-12T12:47:55.2833916-05:00","level":"info","msg":"\nTransferred:   \t    4.916 MiB / 8.583 MiB, 57%, 0 B/s, ETA -\n","stats":{"bytes":5154499,"checks":1,"elapsedTime":0.9983622,"errors":0,"eta":null,"speed":0,"totalBytes":9000003,"totalTransfers":4,"transferring":[{"bytes":2093056,"eta":null,"name":"sous/gros 2.bin","percentage":69,"size":3000000,"speed":2101340.32},{"bytes":61440,"eta":null,"name":"sous/gros 3.bin","percentage":2,"size":3000000,"speed":233452.38}],"transfers":2},"source":"accounting/stats.go:554"}""";

    private const string FinalStatsLine =
        """{"time":"2026-12-12T12:47:56.4196701-05:00","level":"info","msg":"\nTransferred: 8.583 MiB / 8.583 MiB, 100%\n","stats":{"bytes":9000003,"eta":0,"speed":4500001.5,"totalBytes":9000003,"transfers":4},"source":"accounting/stats.go:554"}""";

    private static readonly DateTimeOffset CopiedTime = new(2026, 12, 12, 12, 47, 55, TimeSpan.FromHours(-5));

    [Fact]
    public void Parse_Message_LevelMessageObjectTime_NoStats()
    {
        var entry = RcloneJsonLog.Parse(CopiedLine)!;

        Assert.Equal("info", entry.Level);
        Assert.Equal("Copied (new)", entry.Message);
        Assert.Equal("sous/gros 1.bin", entry.Object);
        Assert.Equal(CopiedTime.AddTicks(189816), entry.Time);
        Assert.Null(entry.Stats);
    }

    [Fact]
    public void Parse_MessageWithoutObject_ObjectNull()
    {
        var entry = RcloneJsonLog.Parse(NoticeLine)!;

        Assert.Equal(("notice", "Failed to copy: directory not found", (string?)null), (entry.Level, entry.Message, entry.Object));
    }

    [Fact]
    public void Parse_Stats_TotalsSpeedUnknownEta_FilesInFlight()
    {
        var stats = RcloneJsonLog.Parse(StatsLine)!.Stats!;

        Assert.Equal(new RunStats(5154499, 9000003, 0, null), stats.Totals);
        Assert.Equal(57, Math.Floor(stats.Totals.Percent));
        Assert.Equal(
            [new FileProgress("sous/gros 2.bin", 2093056, 3000000), new FileProgress("sous/gros 3.bin", 61440, 3000000)],
            stats.Transferring);
    }

    [Fact]
    public void Parse_FinalStats_EtaKnown_NothingInFlight()
    {
        var stats = RcloneJsonLog.Parse(FinalStatsLine)!.Stats!;

        Assert.Equal(new RunStats(9000003, 9000003, 4500001.5, TimeSpan.Zero), stats.Totals);
        Assert.Empty(stats.Transferring);
    }

    [Fact]
    public void Parse_StatsSpeedNotKnownYet_AverageSinceTheStart_TimeLeftAtThatSpeed()
    {
        var stats = RcloneJsonLog.Parse("""{"level":"info","msg":"","stats":{"bytes":5000000,"totalBytes":9000000,"speed":0,"eta":null,"transferTime":2}}""")!.Stats!;

        Assert.Equal(new RunStats(5000000, 9000000, 2500000, TimeSpan.FromSeconds(2)), stats.Totals);
    }

    [Fact]
    public void Parse_StatsSpeedNotKnownYet_NothingSentOrNoTransferTime_StaysUnknown()
    {
        Assert.Equal(new RunStats(0, 9000000, 0, null),
            RcloneJsonLog.Parse("""{"stats":{"bytes":0,"totalBytes":9000000,"speed":0,"eta":null,"transferTime":2}}""")!.Stats!.Totals);
        Assert.Equal(new RunStats(10, 9000000, 0, null),
            RcloneJsonLog.Parse("""{"stats":{"bytes":10,"totalBytes":9000000,"speed":0,"eta":null,"transferTime":0}}""")!.Stats!.Totals);
    }

    [Fact]
    public void Parse_StatsSpeedKnown_RclonesOwn()
    {
        var stats = RcloneJsonLog.Parse("""{"stats":{"bytes":10,"totalBytes":100,"speed":3,"eta":30,"transferTime":1}}""")!.Stats!;

        Assert.Equal(new RunStats(10, 100, 3, TimeSpan.FromSeconds(30)), stats.Totals);
    }

    [Fact]
    public void Parse_StatsEtaInSeconds()
    {
        var stats = RcloneJsonLog.Parse("""{"level":"info","msg":"","stats":{"bytes":10,"totalBytes":100,"speed":5,"eta":90}}""")!.Stats!;

        Assert.Equal(TimeSpan.FromSeconds(90), stats.Totals.Eta);
    }

    [Fact]
    public void Parse_StatsFieldsMissingOrUnknown_Zero()
    {
        var stats = RcloneJsonLog.Parse(
            """{"level":"info","msg":"","stats":{"totalBytes":-1,"transferring":[{"name":"a.txt","bytes":5,"size":-1},{"bytes":1},"x"]}}""")!.Stats!;

        Assert.Equal(new RunStats(0, 0, 0, null), stats.Totals);
        Assert.Equal([new FileProgress("a.txt", 5, 0)], stats.Transferring);
    }

    [Fact]
    public void Parse_FieldsMissing_NeutralValues()
    {
        var before = DateTimeOffset.Now;

        var entry = RcloneJsonLog.Parse("{}")!;

        Assert.Equal(("info", "", (string?)null), (entry.Level, entry.Message, entry.Object));
        Assert.True(entry.Time >= before);
        Assert.Null(entry.Stats);
    }

    [Theory]
    [InlineData("2026/12/12 12:47:55 INFO  : a.txt: Copied (new)")]
    [InlineData("panic: runtime error")]
    [InlineData("")]
    [InlineData("{pas du json")]
    [InlineData("{\"level\":")]
    public void Parse_NotAJsonLogLine_Null(string line)
    {
        Assert.Null(RcloneJsonLog.Parse(line));
    }

    [Fact]
    public void Text_LikeRclonesTextLog_InLocalTime()
    {
        var entry = RcloneJsonLog.Parse(CopiedLine)!;

        var local = entry.Time.LocalDateTime.ToString("yyyy/MM/dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal($"{local} INFO  : sous/gros 1.bin: Copied (new)", RcloneJsonLog.Text(entry));
    }

    [Fact]
    public void Text_LevelPaddedLikeRclone_ObjectLeftOutWhenNone()
    {
        Assert.EndsWith(" NOTICE: Failed to copy: directory not found", RcloneJsonLog.Text(RcloneJsonLog.Parse(NoticeLine)!));
        Assert.EndsWith(" ERROR : Local file system at //?/C:/src: error reading source root directory: directory not found",
            RcloneJsonLog.Text(RcloneJsonLog.Parse(ErrorLine)!));
    }

    [Fact]
    public void Text_ReadByRcloneCliMessages()
    {
        Assert.Equal("sous/gros 1.bin", RcloneCliMessages.ProcessedFile(RcloneJsonLog.Text(RcloneJsonLog.Parse(CopiedLine)!)));
        Assert.Equal("Failed to copy: directory not found", RcloneCliMessages.ErrorMessage(RcloneJsonLog.Text(RcloneJsonLog.Parse(NoticeLine)!)));
        Assert.Equal("Local file system at //?/C:/src: error reading source root directory: directory not found",
            RcloneCliMessages.ErrorMessage(RcloneJsonLog.Text(RcloneJsonLog.Parse(ErrorLine)!)));
    }
}
