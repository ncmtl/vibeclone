using VibeClone.Rclone;

namespace VibeClone.Rclone.Tests;

public class SyncModesTests
{
    [Theory]
    [InlineData(SyncMode.Copy, "copy")]
    [InlineData(SyncMode.Sync, "sync")]
    [InlineData(SyncMode.Bisync, "bisync")]
    public void Subcommand_OnePerMode(SyncMode mode, string command)
    {
        Assert.Equal(command, SyncModes.Subcommand(mode));
    }
}
