using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

public sealed class LogRefreshPacerTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    private readonly LogRefreshPacer _pacer = new(Interval);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    [Fact]
    public void NeverShown_ShownAtOnce()
    {
        Assert.Equal(TimeSpan.Zero, _pacer.Wait(Ms(0)));
        Assert.Equal(TimeSpan.Zero, _pacer.Wait(Ms(5000)));
    }

    [Fact]
    public void ShownJustBefore_WaitsTheRestOfTheInterval()
    {
        _pacer.Shown(Ms(1000));

        Assert.Equal(Interval, _pacer.Wait(Ms(1000)));
        Assert.Equal(Ms(150), _pacer.Wait(Ms(1100)));
        Assert.Equal(Ms(1), _pacer.Wait(Ms(1249)));
    }

    [Fact]
    public void IntervalPassed_ShownAtOnce()
    {
        _pacer.Shown(Ms(1000));

        Assert.Equal(TimeSpan.Zero, _pacer.Wait(Ms(1250)));
        Assert.Equal(TimeSpan.Zero, _pacer.Wait(Ms(9000)));
    }

    [Fact]
    public void ShownAgain_CountsFromThen()
    {
        _pacer.Shown(Ms(1000));
        _pacer.Shown(Ms(2000));

        Assert.Equal(Ms(200), _pacer.Wait(Ms(2050)));
    }

    [Fact]
    public void ClockBeforeTheLastShow_ShownAtOnce()
    {
        _pacer.Shown(Ms(1000));

        Assert.Equal(TimeSpan.Zero, _pacer.Wait(Ms(900)));
    }
}
