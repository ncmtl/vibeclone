using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

public class JobStoreDataFolderTests
{
    private const string AppData = @"C:\Users\Someone\AppData\Roaming";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveDataFolder_NoOverride_UsesAppDataSubfolder(string? overrideValue)
    {
        Assert.Equal(@"C:\Users\Someone\AppData\Roaming\VibeClone", JobStore.ResolveDataFolder(overrideValue, AppData));
    }

    [Fact]
    public void ResolveDataFolder_AbsoluteOverride_UsedAsIs()
    {
        Assert.Equal(@"D:\Dev\VibeCloneData", JobStore.ResolveDataFolder(@"D:\Dev\VibeCloneData", AppData));
    }

    [Fact]
    public void ResolveDataFolder_Override_IsTrimmed()
    {
        Assert.Equal(@"D:\Dev\VibeCloneData", JobStore.ResolveDataFolder(@"  D:\Dev\VibeCloneData  ", AppData));
    }

    [Fact]
    public void ResolveDataFolder_Override_ExpandsEnvironmentVariables()
    {
        // Unique name so parallel tests cannot interfere.
        var name = "VIBECLONE_TEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(name, @"E:\Base");
        try
        {
            Assert.Equal(@"E:\Base\VibeClone-Dev", JobStore.ResolveDataFolder($@"%{name}%\VibeClone-Dev", AppData));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void ResolveDataFolder_RelativeOverride_ResolvedAgainstCurrentDirectory()
    {
        var expected = Path.Combine(Environment.CurrentDirectory, "dev-data");

        Assert.Equal(expected, JobStore.ResolveDataFolder("dev-data", AppData));
    }

    [Fact]
    public void ResolveDataFolder_Override_NormalizesSlashes()
    {
        // The VS Code launch configuration produces "C:\...\Roaming/VibeClone-Dev".
        Assert.Equal(@"C:\Roaming\VibeClone-Dev", JobStore.ResolveDataFolder(@"C:\Roaming/VibeClone-Dev", AppData));
    }

    [Fact]
    public void Constructor_PutsJobsFileInFolder()
    {
        var store = new JobStore(@"D:\Data");

        Assert.Equal(@"D:\Data", store.FolderPath);
        Assert.Equal(@"D:\Data\jobs.json", store.FilePath);
    }
}
