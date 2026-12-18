namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// Fake rclone executables for the tests that start real processes: Windows batch files written in a temporary folder
/// (deleted on dispose), run by cmd.exe when started directly.
/// </summary>
public sealed class FakeRcloneScripts : IDisposable
{
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));

    public FakeRcloneScripts() => Directory.CreateDirectory(Folder);

    /// <summary>Writes a batch file from its lines ("@echo off" added first) and returns its path.</summary>
    public string Write(string name, params string[] lines)
    {
        var path = Path.Combine(Folder, name + ".cmd");
        File.WriteAllLines(path, ["@echo off", .. lines]);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Folder, recursive: true); }
        catch (IOException) { } // a killed process may still hold its file for a moment
    }
}
