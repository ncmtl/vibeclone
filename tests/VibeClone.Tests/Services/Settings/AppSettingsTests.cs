using VibeClone.Services.Settings;

namespace VibeClone.Tests.Services.Settings;

public class AppSettingsTests
{
    [Fact]
    public void Defaults_AreEmpty()
    {
        var settings = new AppSettings();

        Assert.Equal("", settings.RclonePath);
        Assert.Equal("", settings.LogsFolder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveLogsFolder_Empty_LogsInDataFolder(string value)
    {
        var settings = new AppSettings { LogsFolder = value };

        Assert.Equal(Path.Combine(@"C:\data", "logs"), settings.ResolveLogsFolder(@"C:\data"));
    }

    [Fact]
    public void ResolveLogsFolder_Set_UsedTrimmed()
    {
        var settings = new AppSettings { LogsFolder = @"  D:\Journaux  " };

        Assert.Equal(@"D:\Journaux", settings.ResolveLogsFolder(@"C:\data"));
    }

    [Fact]
    public void ResolveLogsFolder_ExpandsEnvironmentVariables()
    {
        var settings = new AppSettings { LogsFolder = @"%TEMP%\logs" };

        Assert.Equal(Path.GetFullPath(Path.Combine(Environment.GetEnvironmentVariable("TEMP")!, "logs")),
            settings.ResolveLogsFolder(@"C:\data"));
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var settings = new AppSettings { RclonePath = "a", LogsFolder = "b", PreviewSizeColumnWidth = 90, PreviewDateColumnWidth = 120 };

        var copy = settings.Clone();
        copy.RclonePath = "x";
        copy.PreviewSizeColumnWidth = 50;

        Assert.Equal("a", settings.RclonePath);
        Assert.Equal(90, settings.PreviewSizeColumnWidth);
        Assert.Equal("b", copy.LogsFolder);
        Assert.Equal(120, copy.PreviewDateColumnWidth);
    }
}
