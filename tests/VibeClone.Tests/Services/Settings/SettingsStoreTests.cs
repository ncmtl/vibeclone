using VibeClone.Services.Jobs;
using VibeClone.Services.Settings;

namespace VibeClone.Tests.Services.Settings;

// Each test works in its own temporary folder: never in the real %APPDATA%.
public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store;

    public SettingsStoreTests()
    {
        _store = new SettingsStore(_folder);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_folder)) return;
        foreach (var file in Directory.GetFiles(_folder)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_folder, recursive: true);
    }

    private void WriteFile(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_store.FilePath, content);
    }

    [Fact]
    public void FilePath_IsSettingsJsonInFolder()
    {
        Assert.Equal(Path.Combine(_folder, "settings.json"), _store.FilePath);
    }

    [Fact]
    public void Load_NoFile_Defaults()
    {
        var result = _store.Load();

        Assert.Equal("", result.Settings.RclonePath);
        Assert.Null(result.MovedAsideTo);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void SaveThenLoad_KeepsValues()
    {
        _store.Save(new AppSettings { RclonePath = @"C:\rclone.exe", LogsFolder = @"D:\logs" });

        var result = _store.Load();

        Assert.Equal(@"C:\rclone.exe", result.Settings.RclonePath);
        Assert.Equal(@"D:\logs", result.Settings.LogsFolder);
        Assert.Null(result.MovedAsideTo);
    }

    [Fact]
    public void Save_CreatesFolderAndLeavesNoTemporaryFile()
    {
        _store.Save(new AppSettings());

        Assert.True(File.Exists(_store.FilePath));
        Assert.Equal([_store.FilePath], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Load_Unreadable_MovedAsideAndDefaults()
    {
        WriteFile("pas du json");

        var result = _store.Load();

        Assert.Equal("", result.Settings.RclonePath);
        Assert.NotNull(result.MovedAsideTo);
        Assert.False(File.Exists(_store.FilePath));
        Assert.Equal("pas du json", File.ReadAllText(result.MovedAsideTo));
        Assert.StartsWith("settings.unreadable-", Path.GetFileName(result.MovedAsideTo));
    }

    [Fact]
    public void Load_NewerVersion_ThrowsAndLeavesFileUntouched()
    {
        const string json = """{ "Version": 99, "RclonePath": "r" }""";
        WriteFile(json);

        Assert.Throws<FileTooNewException>(() => _store.Load());
        Assert.Equal(json, File.ReadAllText(_store.FilePath));
    }

    [Fact]
    public void ReadLanguage_SavedOne_AutomaticWithoutFile()
    {
        Assert.Equal("", _store.ReadLanguage());

        _store.Save(new AppSettings { Language = "en" });

        Assert.Equal("en", _store.ReadLanguage());
    }

    [Theory]
    [InlineData("pas du json")]
    [InlineData("""{ "Version": 99, "Language": "en" }""")]
    public void ReadLanguage_UnusableFile_Automatic_FileLeftForLoad(string content)
    {
        WriteFile(content);

        Assert.Equal("", _store.ReadLanguage());
        Assert.Equal(content, File.ReadAllText(_store.FilePath));
    }

    [Fact]
    public void Save_ReadOnlyFile_Throws()
    {
        _store.Save(new AppSettings());
        File.SetAttributes(_store.FilePath, FileAttributes.ReadOnly);

        Assert.ThrowsAny<Exception>(() => _store.Save(new AppSettings { RclonePath = "x" }));
        Assert.Equal("", new SettingsStore(_folder).Load().Settings.RclonePath);
    }
}
