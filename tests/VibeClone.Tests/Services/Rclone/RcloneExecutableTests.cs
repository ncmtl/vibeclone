using VibeClone.Services.Rclone;

namespace VibeClone.Tests.Services.Rclone;

public class RcloneExecutableTests
{
    [Theory]
    [InlineData(true, "rclone.exe")]
    [InlineData(false, "rclone")]
    public void FileName_DependsOnThePlatform(bool isWindows, string expected)
    {
        Assert.Equal(expected, RcloneExecutable.FileName(isWindows));
    }
}
