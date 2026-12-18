namespace VibeClone.Services.Settings;

/// <summary>How the main window was shown when it was closed.</summary>
public enum WindowMode { Normal, Maximized, FullScreen }

/// <summary>
/// Main window as it was when the application was closed, to reopen it the same way: its position (physical
/// pixels, top-left corner) and size (device-independent pixels) when not maximized, and whether it was maximized or
/// full screen (it then gets back the normal position and size when restored).
/// </summary>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, WindowMode Mode);
