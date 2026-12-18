namespace VibeClone.Services.Rclone;

/// <summary>
/// The rclone executable as the application names it (the file the rclone path setting points to), independently of
/// the implementation that runs it.
/// </summary>
public static class RcloneExecutable
{
    /// <summary>File name of the rclone executable on the platform.</summary>
    public static string FileName(bool isWindows) => isWindows ? "rclone.exe" : "rclone";
}
