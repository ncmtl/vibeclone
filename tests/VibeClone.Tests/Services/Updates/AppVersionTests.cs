using VibeClone.Services.Updates;

namespace VibeClone.Tests.Services.Updates;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.2.0", "1.2.0")]
    [InlineData("1.2.0+3f2a9c1d", "1.2.0")]
    [InlineData("0.0.0-dev+3f2a9c1d", "0.0.0-dev")]
    [InlineData(" 2.0.1 ", "2.0.1")]
    public void Display_WithoutSourceRevision(string informational, string expected)
    {
        Assert.Equal(expected, AppVersion.Display(informational));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("+3f2a9c1d")]
    public void Display_NoVersion_QuestionMark(string? informational)
    {
        Assert.Equal("?", AppVersion.Display(informational));
    }

    [Fact]
    public void Current_DevelopmentBuild()
    {
        // VibeClone.csproj: <Version>0.0.0-dev</Version>, replaced by tools/Publish.cs
        Assert.Equal("0.0.0-dev", AppVersion.Current);
    }
}
