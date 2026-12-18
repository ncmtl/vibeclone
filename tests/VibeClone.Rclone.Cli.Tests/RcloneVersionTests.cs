using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

public class RcloneVersionTests
{
    [Fact]
    public void Parse_RealOutput()
    {
        const string output = """
            rclone v1.68.2
            - os/version: Microsoft Windows 11 Pro 24H2 (64 bit)
            - os/kernel: 10.0.26100.2605 (x86_64)
            - os/type: windows
            - go/version: go1.23.3
            """;

        Assert.Equal(new Version(1, 68, 2), RcloneVersion.Parse(output));
    }

    [Theory]
    [InlineData("rclone v1.69.0-beta.8360.abc123", 1, 69, 0)]
    [InlineData("rclone v1.70.0-DEV", 1, 70, 0)]
    [InlineData("  rclone v2.0.10\r\n", 2, 0, 10)]
    [InlineData("RCLONE V1.66.0", 1, 66, 0)]
    public void Parse_Variants(string output, int major, int minor, int patch)
    {
        Assert.Equal(new Version(major, minor, patch), RcloneVersion.Parse(output));
    }

    [Fact]
    public void Parse_WithoutPatch()
    {
        Assert.Equal(new Version(1, 66), RcloneVersion.Parse("rclone v1.66"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Usage: other-tool [options]")]
    [InlineData("rclone version unknown")]
    [InlineData("something rclone v1.68.2")]
    [InlineData("rclone v99999999.1.0")]
    public void Parse_Unrecognized_Null(string? output)
    {
        Assert.Null(RcloneVersion.Parse(output));
    }
}
