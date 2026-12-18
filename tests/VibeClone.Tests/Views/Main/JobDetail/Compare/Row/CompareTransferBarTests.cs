using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

public class CompareTransferBarTests
{
    private static (CompareTransferBar Bar, Border Fill) Shown(double fraction)
    {
        var bar = new CompareTransferBar(Colors.Green) { Width = 200, Height = 3, Fraction = fraction };
        new Window { Content = bar, Width = 300, Height = 100 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (bar, bar.Children.OfType<Border>().Single());
    }

    [AvaloniaFact]
    public void Fill_ThePartDone_InTheColor()
    {
        var (bar, fill) = Shown(0.25);

        Assert.Equal(50, fill.Bounds.Width);
        Assert.Equal(Colors.Green, bar.Color);
        Assert.Equal(Colors.Green, ((ISolidColorBrush)fill.Background!).Color);
    }

    [AvaloniaFact]
    public void Track_FaintColor_UnderTheWholeBar()
    {
        var (bar, _) = Shown(0.25);

        var track = (ISolidColorBrush)bar.Background!;
        Assert.Equal(Colors.Green, track.Color);
        Assert.True(track.Opacity < 1);
    }

    [AvaloniaTheory]
    [InlineData(0, 0)]
    [InlineData(1, 200)]
    [InlineData(1.5, 200)]
    [InlineData(-0.5, 0)]
    public void Fraction_Clamped(double fraction, double fillWidth)
    {
        var (bar, fill) = Shown(fraction);

        Assert.Equal(Math.Clamp(fraction, 0, 1), bar.Fraction);
        Assert.Equal(fillWidth, fill.Bounds.Width);
    }

    [AvaloniaFact]
    public void FractionChanged_FillFollows()
    {
        var (bar, fill) = Shown(0.25);

        bar.Fraction = 0.75;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(150, fill.Bounds.Width);
    }
}
