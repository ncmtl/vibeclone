using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

// Fake rclone executables are created in a temporary folder.
public sealed class RcloneLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "VibeClone.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    /// <summary>Creates an empty folder under the test root.</summary>
    private string Folder(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Creates a folder holding a (fake) rclone executable; returns the executable path.</summary>
    private string FolderWithRclone(string name)
    {
        var path = Path.Combine(Folder(name), RcloneLocator.ExecutableName);
        File.WriteAllText(path, "");
        return path;
    }

    private static string PathVariable(params string[] folders) => string.Join(Path.PathSeparator, folders);

    [Fact]
    public void Configured_ReturnedEvenIfMissing()
    {
        var location = RcloneLocator.Locate(@"C:\nulle-part\rclone.exe", null);

        Assert.Equal(new RcloneLocation(@"C:\nulle-part\rclone.exe", IsConfigured: true), location);
    }

    [Fact]
    public void Configured_TrimmedUnquotedAndExpanded()
    {
        var location = RcloneLocator.Locate("  \"%TEMP%\\rclone.exe\" ", null);

        Assert.Equal(Path.Combine(Environment.GetEnvironmentVariable("TEMP")!, "rclone.exe"), location.Path);
        Assert.True(location.IsConfigured);
    }

    [Fact]
    public void Configured_TakesPrecedenceOverAutomatic()
    {
        var inPath = Path.GetDirectoryName(FolderWithRclone("bin"))!;

        Assert.Equal("C:\\autre\\rclone.exe", RcloneLocator.Locate("C:\\autre\\rclone.exe", PathVariable(inPath)).Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NotConfigured_SearchesAutomatically(string? configured)
    {
        var exe = FolderWithRclone("bin");

        var location = RcloneLocator.Locate(configured, PathVariable(Path.GetDirectoryName(exe)!));

        Assert.Equal(new RcloneLocation(exe, IsConfigured: false), location);
    }

    [Fact]
    public void Path_FirstMatchWins()
    {
        var first = FolderWithRclone("first");
        var second = FolderWithRclone("second");

        var location = RcloneLocator.Locate(null, PathVariable(Folder("empty"), Path.GetDirectoryName(first)!, Path.GetDirectoryName(second)!));

        Assert.Equal(first, location.Path);
    }

    [Fact]
    public void Path_QuotedAndInvalidEntries_Handled()
    {
        var exe = FolderWithRclone("with space");

        var location = RcloneLocator.Locate(null, PathVariable("", "  ", "C:\\bad<|>path", $"\"{Path.GetDirectoryName(exe)}\""));

        Assert.Equal(exe, location.Path);
    }

    [Fact]
    public void Path_FolderNamedLikeExecutable_Ignored()
    {
        Directory.CreateDirectory(Path.Combine(Folder("trap"), RcloneLocator.ExecutableName));

        var location = RcloneLocator.Locate(null, PathVariable(Path.Combine(_root, "trap")));

        Assert.Null(location.Path);
    }

    [Fact]
    public void UsualFolders_LookedInWhenNotInPath()
    {
        var exe = FolderWithRclone("homebrew");

        var location = RcloneLocator.Locate(null, PathVariable(Folder("empty")), [Folder("missing"), Path.GetDirectoryName(exe)!]);

        Assert.Equal(new RcloneLocation(exe, IsConfigured: false), location);
    }

    [Fact]
    public void UsualFolders_AfterPath()
    {
        var inPath = FolderWithRclone("bin");
        var usual = FolderWithRclone("homebrew");

        var location = RcloneLocator.Locate(null, PathVariable(Path.GetDirectoryName(inPath)!), [Path.GetDirectoryName(usual)!]);

        Assert.Equal(inPath, location.Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NothingFound_NullPath(string? pathVariable)
    {
        Assert.Equal(new RcloneLocation(null, IsConfigured: false), RcloneLocator.Locate(null, pathVariable));
    }

    [Fact]
    public void SplitPath_SkipsEmptyAndTrims()
    {
        var parts = RcloneLocator.SplitPath(PathVariable(" C:\\a ", "", "\"C:\\b c\"", " "));

        Assert.Equal(["C:\\a", "C:\\b c"], parts);
    }
}
