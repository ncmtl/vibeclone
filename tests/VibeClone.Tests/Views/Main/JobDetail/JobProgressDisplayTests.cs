using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

public class JobProgressDisplayTests
{
    private static readonly JobDefinition Definition =
        new() { Name = "Docs", Source = @"C:\Docs", Destination = "nas:docs", Mode = SyncMode.Sync, Transfers = 4 };

    [Fact]
    public void Title_RunningOrStopped()
    {
        Assert.Equal(@"Miroir en cours : C:\Docs → nas:docs", JobProgressDisplay.Title(Definition, running: true));
        Assert.Equal(@"Miroir arrêté : C:\Docs → nas:docs", JobProgressDisplay.Title(Definition, running: false));
        var copy = Definition.Clone();
        copy.Mode = SyncMode.Copy;
        Assert.Equal(@"Copie arrêtée : C:\Docs → nas:docs", JobProgressDisplay.Title(copy, running: false));
    }

    [Fact]
    public void StoppedStats_DoneOfTotal()
    {
        Assert.Equal("320,0 Mo / 1,4 Go", JobProgressDisplay.StoppedStats(new RunStats(320_000_000, 1_400_000_000, 5, TimeSpan.FromSeconds(3))));
    }

    [Fact]
    public void Stats_DoneSpeedTransfersRemaining()
    {
        var stats = new RunStats(320_000_000, 1_400_000_000, 12_000_000, TimeSpan.FromSeconds(100));

        Assert.Equal("320,0 Mo / 1,4 Go · 12,0 Mo/s · 4 transferts · reste ~2 min", JobProgressDisplay.Stats(Definition, stats));
    }

    [Fact]
    public void Stats_TimeLeftUnknown_NotShown()
    {
        var stats = new RunStats(0, 1_400_000_000, 0, null);

        Assert.EndsWith("4 transferts", JobProgressDisplay.Stats(Definition, stats));
    }

    [Theory]
    [InlineData(0.2, "~1 s")]
    [InlineData(44.1, "~45 s")]
    [InlineData(60, "~1 min")]
    [InlineData(61, "~2 min")]
    [InlineData(3600, "~60 min")]
    public void Remaining_SecondsUnderAMinute_ThenMinutes(double seconds, string expected)
    {
        Assert.Equal(expected, JobProgressDisplay.Remaining(TimeSpan.FromSeconds(seconds)));
    }
}
