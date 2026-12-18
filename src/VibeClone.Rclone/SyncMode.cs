namespace VibeClone.Rclone;

/// <summary>How a job synchronizes its source and destination: the rclone command of the same name.</summary>
public enum SyncMode { Copy, Sync, Bisync }

public static class SyncModes
{
    /// <summary>rclone subcommand of a mode ("copy", "sync", "bisync").</summary>
    public static string Subcommand(SyncMode mode) => mode switch
    {
        SyncMode.Copy => "copy",
        SyncMode.Sync => "sync",
        _ => "bisync",
    };
}
