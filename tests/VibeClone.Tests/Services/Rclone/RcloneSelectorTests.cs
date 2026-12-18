using VibeClone.Rclone.Cli;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Rclone;

namespace VibeClone.Tests.Services.Rclone;

public class RcloneSelectorTests
{
    [Theory]
    [InlineData("mock")]
    [InlineData("MOCK")]
    [InlineData(" Mock ")]
    public void Mock_Requested(string value)
    {
        Assert.True(RcloneSelector.IsMockRequested(value));
        Assert.IsType<RcloneMock>(RcloneSelector.Create(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("real")]
    [InlineData("mocked")]
    public void Otherwise_RealRclone(string? value)
    {
        Assert.False(RcloneSelector.IsMockRequested(value));
        Assert.IsType<RcloneCli>(RcloneSelector.Create(value));
    }
}
