using System;
using System.ComponentModel;
using System.Diagnostics;

namespace VibeClone.Services.Shell;

/// <summary>Opens a file or a folder the way Windows does (the application set for the file type, Explorer for a folder).</summary>
public interface IShellLauncher
{
    /// <summary>Opens the file or folder; returns why it could not be opened, null once opened.</summary>
    string? Open(string path);
}

/// <summary>The real launcher: the system shell (Process.Start with UseShellExecute).</summary>
public sealed class ShellLauncher : IShellLauncher
{
    public string? Open(string path)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return ex.Message;
        }
    }
}
