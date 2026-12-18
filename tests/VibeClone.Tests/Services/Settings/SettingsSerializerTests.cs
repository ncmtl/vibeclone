using System.Text.Json;
using VibeClone.Services.Jobs;
using VibeClone.Services.Settings;

namespace VibeClone.Tests.Services.Settings;

public class SettingsSerializerTests
{
    [Fact]
    public void SerializeThenParse_KeepsValues()
    {
        var settings = new AppSettings { RclonePath = @"C:\Outils\rclone.exe", LogsFolder = @"D:\Journaux é" };

        var parsed = SettingsSerializer.Parse(SettingsSerializer.Serialize(settings), "settings.json");

        Assert.Equal(settings.RclonePath, parsed.RclonePath);
        Assert.Equal(settings.LogsFolder, parsed.LogsFolder);
    }

    [Fact]
    public void Language_Kept_AutomaticWhenMissing()
    {
        var json = SettingsSerializer.Serialize(new AppSettings { Language = "fr" });

        Assert.Equal("fr", SettingsSerializer.Parse(json, "settings.json").Language);
        Assert.Equal("", SettingsSerializer.Parse("""{ "Version": 1 }""", "settings.json").Language);
    }

    [Fact]
    public void SerializeThenParse_KeepsPreviewColumnWidths()
    {
        var settings = new AppSettings { PreviewSizeColumnWidth = 85, PreviewDateColumnWidth = 142.5 };

        var parsed = SettingsSerializer.Parse(SettingsSerializer.Serialize(settings), "settings.json");

        Assert.Equal(85, parsed.PreviewSizeColumnWidth);
        Assert.Equal(142.5, parsed.PreviewDateColumnWidth);
    }

    [Fact]
    public void Serialize_WritesVersionAndReadableAccents()
    {
        var json = SettingsSerializer.Serialize(new AppSettings { LogsFolder = "é" });

        Assert.Contains($"\"Version\": {SettingsSerializer.CurrentVersion}", json);
        Assert.Contains("\"é\"", json);
    }

    [Fact]
    public void Parse_MissingProperties_Defaults()
    {
        var settings = SettingsSerializer.Parse("""{ "Version": 1 }""", "settings.json");

        Assert.Equal("", settings.RclonePath);
        Assert.Equal("", settings.LogsFolder);
        Assert.Equal(0, settings.PreviewSizeColumnWidth);
        Assert.Equal(0, settings.PreviewDateColumnWidth);
        Assert.Equal(AppSettings.DefaultLogsToKeep, settings.LogsToKeep);
        Assert.True(settings.CheckUpdatesAtStartup);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void SerializeThenParse_KeepsLogsToKeep(int keep)
    {
        var parsed = SettingsSerializer.Parse(SettingsSerializer.Serialize(new AppSettings { LogsToKeep = keep }), "settings.json");

        Assert.Equal(keep, parsed.LogsToKeep);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SerializeThenParse_KeepsCheckUpdatesAtStartup(bool check)
    {
        var json = SettingsSerializer.Serialize(new AppSettings { CheckUpdatesAtStartup = check });

        Assert.Contains($"\"CheckUpdatesAtStartup\": {(check ? "true" : "false")}", json);
        Assert.Equal(check, SettingsSerializer.Parse(json, "settings.json").CheckUpdatesAtStartup);
    }

    [Fact]
    public void Parse_NullJson_Defaults()
    {
        Assert.Equal("", SettingsSerializer.Parse("null", "settings.json").RclonePath);
    }

    [Fact]
    public void Parse_UnknownProperties_Ignored()
    {
        var settings = SettingsSerializer.Parse("""{ "Version": 1, "RclonePath": "r", "Other": 3 }""", "settings.json");

        Assert.Equal("r", settings.RclonePath);
    }

    [Theory]
    [InlineData("pas du json")]
    [InlineData("[]")]
    [InlineData("""{ "RclonePath": "r" }""")]
    [InlineData("""{ "Version": 0 }""")]
    [InlineData("""{ "Version": "1" }""")]
    [InlineData("""{ "Version": 1, "RclonePath": 5 }""")]
    [InlineData("""{ "Version": 1, "LogsFolder": [] }""")]
    [InlineData("""{ "Version": 1, "LogsToKeep": -1 }""")]
    [InlineData("""{ "Version": 1, "LogsToKeep": 2.5 }""")]
    [InlineData("""{ "Version": 1, "LogsToKeep": "cent" }""")]
    [InlineData("""{ "Version": 1, "PreviewSizeColumnWidth": "90" }""")]
    [InlineData("""{ "Version": 1, "PreviewDateColumnWidth": null, "PreviewSizeColumnWidth": true }""")]
    [InlineData("""{ "Version": 1, "CheckUpdatesAtStartup": "oui" }""")]
    [InlineData("""{ "Version": 1, "CheckUpdatesAtStartup": 0 }""")]
    public void Parse_Invalid_Throws(string json)
    {
        Assert.ThrowsAny<JsonException>(() => SettingsSerializer.Parse(json, "settings.json"));
    }

    [Fact]
    public void Parse_NewerVersion_ThrowsFileTooNew()
    {
        var ex = Assert.Throws<FileTooNewException>(() => SettingsSerializer.Parse("""{ "Version": 99 }""", "settings.json"));

        Assert.Equal(99, ex.Version);
    }

    [Fact]
    public void SerializeThenParse_KeepsTheWindow()
    {
        var settings = new AppSettings { Window = new WindowPlacement(-1800, 40, 1300.5, 820, WindowMode.Maximized) };

        var parsed = SettingsSerializer.Parse(SettingsSerializer.Serialize(settings), "settings.json");

        Assert.Equal(settings.Window, parsed.Window);
    }

    [Fact]
    public void Window_NeverSaved_NotWritten_ReadAsNull()
    {
        var json = SettingsSerializer.Serialize(new AppSettings());

        Assert.DoesNotContain("Window", json);
        Assert.Null(SettingsSerializer.Parse(json, "settings.json").Window);
    }

    [Fact]
    public void Window_ModeWrittenAsText()
    {
        var json = SettingsSerializer.Serialize(new AppSettings { Window = new WindowPlacement(0, 0, 1000, 700, WindowMode.FullScreen) });

        Assert.Contains("\"Mode\": \"FullScreen\"", json);
    }

    [Fact]
    public void Window_MissingValues_Defaults_NormalMode()
    {
        var settings = SettingsSerializer.Parse("""{ "Version": 1, "Window": { "Width": 1000, "Height": 700 } }""", "settings.json");

        Assert.Equal(new WindowPlacement(0, 0, 1000, 700, WindowMode.Normal), settings.Window);
    }

    [Theory]
    [InlineData("""{ "Version": 1, "Window": 3 }""")]
    [InlineData("""{ "Version": 1, "Window": { "X": "10" } }""")]
    [InlineData("""{ "Version": 1, "Window": { "Mode": "Tiny" } }""")]
    [InlineData("""{ "Version": 1, "Window": { "Mode": "1" } }""")]
    [InlineData("""{ "Version": 1, "Window": { "Mode": 1 } }""")]
    public void Window_Invalid_Throws(string json)
    {
        Assert.ThrowsAny<JsonException>(() => SettingsSerializer.Parse(json, "settings.json"));
    }
}
