using VibeClone.Services.Shell;

namespace VibeClone.Tests;

/// <summary>Shell launcher for the UI tests: remembers what it was asked to open, opens nothing.</summary>
public sealed class FakeShellLauncher : IShellLauncher
{
    /// <summary>Files and folders opened, in order.</summary>
    public List<string> Opened { get; } = new();

    /// <summary>Error to return (null: opened).</summary>
    public string? Error { get; set; }

    public string? Open(string path)
    {
        Opened.Add(path);
        return Error;
    }
}
