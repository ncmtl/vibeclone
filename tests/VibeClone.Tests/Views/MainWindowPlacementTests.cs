using Avalonia;
using Avalonia.Controls;
using VibeClone.Services.Settings;
using VibeClone.Views;

namespace VibeClone.Tests.Views;

public class MainWindowPlacementTests
{
    private static readonly Size MinSize = new(900, 600);

    // Primary screen 1920 × 1080 (taskbar of 48 px), a second one on its left at 150 %
    private static readonly ScreenArea Primary = new(new PixelRect(0, 0, 1920, 1032), 1);
    private static readonly ScreenArea Left = new(new PixelRect(-2880, 0, 2880, 1680), 1.5);

    private static WindowPlacement Saved(int x, int y, double width = 1200, double height = 760, WindowMode mode = WindowMode.Normal) =>
        new(x, y, width, height, mode);

    // ------------------------------------------------------------------ Tracking

    [Fact]
    public void Capture_AtFirst_ThePlacementItStartedWith()
    {
        var placement = new MainWindowPlacement(new PixelPoint(100, 80), new Size(1200, 760));

        Assert.Equal(Saved(100, 80), placement.Capture());
    }

    [Fact]
    public void Normal_MovedAndResized_Kept()
    {
        var placement = new MainWindowPlacement(new PixelPoint(100, 80), new Size(1200, 760));

        placement.Track(WindowState.Normal, new PixelPoint(300, 200), new Size(1000, 700));

        Assert.Equal(Saved(300, 200, 1000, 700), placement.Capture());
    }

    [Theory]
    [InlineData(WindowState.Maximized, WindowMode.Maximized)]
    [InlineData(WindowState.FullScreen, WindowMode.FullScreen)]
    public void MaximizedOrFullScreen_ModeSaved_WithTheNormalPlacement(WindowState state, WindowMode mode)
    {
        var placement = new MainWindowPlacement(new PixelPoint(100, 80), new Size(1200, 760));

        // Maximized: the window takes the screen, those bounds are not its own
        placement.Track(state, new PixelPoint(-8, -8), new Size(1936, 1048));

        Assert.Equal(Saved(100, 80, mode: mode), placement.Capture());
    }

    [Fact]
    public void Restored_BackToNormal()
    {
        var placement = new MainWindowPlacement(new PixelPoint(100, 80), new Size(1200, 760));
        placement.Track(WindowState.Maximized, new PixelPoint(-8, -8), new Size(1936, 1048));

        placement.Track(WindowState.Normal, new PixelPoint(100, 80), new Size(1200, 760));

        Assert.Equal(WindowMode.Normal, placement.Capture().Mode);
    }

    [Fact]
    public void Minimized_KeepsTheModeBefore()
    {
        var placement = new MainWindowPlacement(new PixelPoint(100, 80), new Size(1200, 760));
        placement.Track(WindowState.Maximized, new PixelPoint(-8, -8), new Size(1936, 1048));

        placement.Track(WindowState.Minimized, new PixelPoint(-32000, -32000), new Size(160, 28));

        Assert.Equal(Saved(100, 80, mode: WindowMode.Maximized), placement.Capture());
    }

    // ------------------------------------------------------------------ Fit

    [Fact]
    public void Fit_OnAScreen_PositionAndSizeKept()
    {
        Assert.Equal((new PixelPoint(100, 80), new Size(1200, 760)), MainWindowPlacement.Fit(Saved(100, 80), [Primary, Left], MinSize));
    }

    [Fact]
    public void Fit_OnTheSecondScreen_Kept()
    {
        var (position, _) = MainWindowPlacement.Fit(Saved(-2500, 100), [Primary, Left], MinSize);

        Assert.Equal(new PixelPoint(-2500, 100), position);
    }

    [Fact]
    public void Fit_ScreenUnplugged_CenteredOnThePrimary()
    {
        var (position, size) = MainWindowPlacement.Fit(Saved(-2500, 100), [Primary], MinSize);

        Assert.Null(position);
        Assert.Equal(new Size(1200, 760), size);
    }

    [Fact]
    public void Fit_PartlyOff_TitleBarStillReachable_Kept()
    {
        // Only its left 200 px are on the screen, enough to grab it
        var (position, _) = MainWindowPlacement.Fit(Saved(1720, 500), [Primary], MinSize);

        Assert.Equal(new PixelPoint(1720, 500), position);
    }

    [Fact]
    public void Fit_SnappedToTheTop_AFewPixelsAbove_Kept()
    {
        // Windows' invisible border: the window's rectangle starts 7 px above the screen
        Assert.Equal(new PixelPoint(100, -7), MainWindowPlacement.Fit(Saved(100, -7), [Primary], MinSize).Position);
    }

    [Theory]
    [InlineData(1870, 500)] // 50 px on the screen
    [InlineData(100, -100)] // title bar above the screen
    [InlineData(100, 1025)] // title bar on the taskbar (7 px above it)
    public void Fit_TitleBarOutOfReach_Centered(int x, int y)
    {
        Assert.Null(MainWindowPlacement.Fit(Saved(x, y), [Primary], MinSize).Position);
    }

    [Fact]
    public void Fit_LargerThanTheScreen_BoundedToItsWorkingArea()
    {
        // The left screen: 2880 × 1680 px at 150 % = 1920 × 1120
        var (_, size) = MainWindowPlacement.Fit(Saved(-2800, 0, 2500, 1500), [Primary, Left], MinSize);

        Assert.Equal(new Size(1920, 1120), size);
    }

    [Fact]
    public void Fit_SmallerThanTheMinimum_Enlarged()
    {
        var (_, size) = MainWindowPlacement.Fit(Saved(100, 80, 400, 300), [Primary], MinSize);

        Assert.Equal(MinSize, size);
    }

    [Fact]
    public void Fit_NoScreenKnown_SizeOnly()
    {
        Assert.Equal((null, new Size(1200, 760)), MainWindowPlacement.Fit(Saved(100, 80), [], MinSize));
    }
}
