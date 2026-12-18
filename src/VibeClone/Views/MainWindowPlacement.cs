using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using VibeClone.Services.Settings;

namespace VibeClone.Views;

/// <summary>A screen as the placement rules see it: its working area (physical pixels, without the taskbar) and its scaling.</summary>
public sealed record ScreenArea(PixelRect WorkingArea, double Scaling);

/// <summary>
/// Placement of the main window, saved on close and restored at the next start (settings.json). Follows the window
/// while it is shown (<see cref="Track"/>): the position and size it has when neither maximized nor full screen
/// (those it gets back when restored), and its last mode other than minimized. <see cref="Fit"/> checks a saved
/// placement against the screens there are now (one may have been unplugged).
/// </summary>
public sealed class MainWindowPlacement
{
    /// <summary>
    /// Part of the top of the window that must be on a screen to keep the saved position, enough to grab it: on its
    /// first <see cref="GrabBand"/> (the title bar), <see cref="GrabWidth"/> × <see cref="GrabHeight"/> at least (a
    /// window snapped to the top of the screen is a few pixels above it, its invisible border).
    /// </summary>
    public const double GrabBand = 30;
    public const double GrabWidth = 100;
    public const double GrabHeight = 10;

    private PixelPoint _position;
    private Size _size;
    private WindowMode _mode = WindowMode.Normal;

    public MainWindowPlacement(PixelPoint position, Size size)
    {
        _position = position;
        _size = size;
    }

    /// <summary>
    /// The window moved, was resized or changed state: its position and size are kept only in the normal state
    /// (maximized or full screen, they are the screen's); minimized keeps the previous mode.
    /// </summary>
    public void Track(WindowState state, PixelPoint position, Size size)
    {
        switch (state)
        {
            case WindowState.Normal:
                _mode = WindowMode.Normal;
                _position = position;
                _size = size;
                break;
            case WindowState.Maximized:
                _mode = WindowMode.Maximized;
                break;
            case WindowState.FullScreen:
                _mode = WindowMode.FullScreen;
                break;
        }
    }

    /// <summary>What to save on close.</summary>
    public WindowPlacement Capture() => new(_position.X, _position.Y, _size.Width, _size.Height, _mode);

    /// <summary>
    /// Where to open the window from a saved placement: its size (at least <paramref name="minSize"/>, at most the
    /// screen's working area) and its position, kept if enough of the top of the window (<see cref="GrabWidth"/> ×
    /// <see cref="GrabHeight"/>) is on one of the <paramref name="screens"/>, otherwise null: centered on the first
    /// screen (the primary one), which also bounds the size.
    /// </summary>
    public static (PixelPoint? Position, Size Size) Fit(WindowPlacement saved, IReadOnlyList<ScreenArea> screens, Size minSize)
    {
        var size = new Size(Math.Max(saved.Width, minSize.Width), Math.Max(saved.Height, minSize.Height));
        foreach (var screen in screens)
        {
            var top = new PixelRect(saved.X, saved.Y, (int)(size.Width * screen.Scaling), (int)(GrabBand * screen.Scaling));
            var visible = top.Intersect(screen.WorkingArea);
            if (visible.Width >= GrabWidth * screen.Scaling && visible.Height >= GrabHeight * screen.Scaling)
                return (new PixelPoint(saved.X, saved.Y), Bound(size, screen, minSize));
        }
        return (null, screens.Count > 0 ? Bound(size, screens[0], minSize) : size);
    }

    // No larger than the screen's working area, no smaller than the window's minimum size.
    private static Size Bound(Size size, ScreenArea screen, Size minSize) => new(
        Math.Max(minSize.Width, Math.Min(size.Width, screen.WorkingArea.Width / screen.Scaling)),
        Math.Max(minSize.Height, Math.Min(size.Height, screen.WorkingArea.Height / screen.Scaling)));
}
