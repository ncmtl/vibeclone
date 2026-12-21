using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

public class JobDefinitionTests
{
    [Fact]
    public void NewJobs_HaveDistinctIds()
    {
        Assert.NotEqual(new JobDefinition().Id, new JobDefinition().Id);
    }

    [Fact]
    public void NewJob_Defaults()
    {
        var job = new JobDefinition();

        Assert.Equal("", job.Name);   // display name chosen by the UI
        Assert.Equal(SyncMode.Copy, job.Mode);
        Assert.Equal(CompareMode.SizeAndDate, job.Compare);
        Assert.Equal(DeletionMode.Delete, job.Deletion);
        Assert.Equal(1, job.Transfers);
        Assert.Empty(job.Include);
        Assert.Empty(job.Exclude);
        Assert.True(job.ExcludeSystem);
        Assert.True(job.ExcludeTemp);
        Assert.False(job.ExcludeDev);
    }

    [Fact]
    public void ToSyncRequest_CopiesWhatRcloneNeeds()
    {
        var job = new JobDefinition
        {
            Name = "Docs",
            Source = "a",
            Destination = "b",
            Mode = SyncMode.Sync,
            Compare = CompareMode.Checksum,
            Deletion = DeletionMode.MoveToBackupDir,
            BackupDir = "c",
            Transfers = 16,
            BwLimit = "1M",
            ExcludeSystem = false,
            ExcludeTemp = true,
            ExcludeDev = true,
        };
        job.Include.Add("*.txt");
        job.Exclude.AddRange(["*.bak", "*.tmp"]);

        var request = job.ToSyncRequest();

        Assert.Equal("a", request.Source);
        Assert.Equal("b", request.Destination);
        Assert.Equal(SyncMode.Sync, request.Mode);
        Assert.Equal(CompareMode.Checksum, request.Compare);
        Assert.Equal(DeletionMode.MoveToBackupDir, request.Deletion);
        Assert.Equal("c", request.BackupDir);
        Assert.Equal(16, request.Transfers);
        Assert.Equal("1M", request.BwLimit);
        Assert.Equal(["*.txt"], request.Include);
        Assert.Equal(["*.bak", "*.tmp"], request.Exclude);
        Assert.False(request.ExcludeSystem);
        Assert.True(request.ExcludeTemp);
        Assert.True(request.ExcludeDev);
    }

    [Theory]
    [InlineData(SyncMode.Bisync, true)]
    [InlineData(SyncMode.Sync, false)]
    [InlineData(SyncMode.Copy, false)]
    public void ToSyncRequest_DataFolder_BisyncWorkDirThereForABidirectionalJobOnly(SyncMode mode, bool expected)
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = mode };

        var request = job.ToSyncRequest(@"C:\Data");

        Assert.Equal(expected ? JobStore.BisyncWorkDir(@"C:\Data", job.Id, "a", "b") : null, request.BisyncWorkDir);
        Assert.Equal((job.Source, job.Destination, job.Mode), (request.Source, request.Destination, request.Mode));
    }

    [Fact]
    public void ToSyncRequest_FiltersAreACopy()
    {
        var job = new JobDefinition();
        job.Exclude.Add("*.bak");

        var request = job.ToSyncRequest();
        job.Exclude.Add("*.tmp");

        Assert.Equal(["*.bak"], request.Exclude);
    }

    [Fact]
    public void Clone_CopiesConfigurationWithNewId()
    {
        var job = new JobDefinition
        {
            Name = "Docs",
            Source = "a",
            Destination = "b",
            Mode = SyncMode.Sync,
            Compare = CompareMode.SizeOnly,
            Deletion = DeletionMode.MoveToBackupDir,
            BackupDir = "c",
            Transfers = 16,
            BwLimit = "1M",
            ExcludeSystem = false,
            ExcludeTemp = false,
            ExcludeDev = true,
        };
        job.Include.Add("*.txt");
        job.Exclude.Add("*.bak");

        var clone = job.Clone();

        Assert.NotEqual(job.Id, clone.Id);
        Assert.Equal("Docs", clone.Name);
        Assert.Equal(job.Source, clone.Source);
        Assert.Equal(job.Destination, clone.Destination);
        Assert.Equal(job.Mode, clone.Mode);
        Assert.Equal(job.Compare, clone.Compare);
        Assert.Equal(job.Deletion, clone.Deletion);
        Assert.Equal(job.BackupDir, clone.BackupDir);
        Assert.Equal(job.Transfers, clone.Transfers);
        Assert.Equal(job.BwLimit, clone.BwLimit);
        Assert.Equal(job.Include, clone.Include);
        Assert.Equal(job.Exclude, clone.Exclude);
        Assert.Equal(job.ExcludeSystem, clone.ExcludeSystem);
        Assert.Equal(job.ExcludeTemp, clone.ExcludeTemp);
        Assert.Equal(job.ExcludeDev, clone.ExcludeDev);
    }

    [Fact]
    public void Clone_RuleListsAreIndependent()
    {
        var job = new JobDefinition();
        job.Include.Add("*.txt");

        var clone = job.Clone();
        clone.Include.Add("*.md");
        clone.Exclude.Add("*.bak");

        Assert.Equal(["*.txt"], job.Include);
        Assert.Empty(job.Exclude);
    }

    // ------------------------------------------------------------------ HasSameSettings

    /// <summary>Settings properties: every public property but Id (found by reflection, so new properties are covered).</summary>
    public static TheoryData<string> SettingsProperties() =>
        new(typeof(JobDefinition).GetProperties().Where(p => p.Name != nameof(JobDefinition.Id)).Select(p => p.Name));

    /// <summary>Changes one property of the job, whatever its type.</summary>
    private static void Change(JobDefinition job, string propertyName)
    {
        var property = typeof(JobDefinition).GetProperty(propertyName)!;
        var value = property.GetValue(job);
        switch (value)
        {
            case List<string> list: list.Add("changé"); break;
            case string s: property.SetValue(job, s + "changé"); break;
            case bool b: property.SetValue(job, !b); break;
            case int i: property.SetValue(job, i + 1); break;
            case Enum e:
                var values = Enum.GetValues(e.GetType());
                property.SetValue(job, values.GetValue((Array.IndexOf(values, e) + 1) % values.Length));
                break;
            default: throw new NotSupportedException($"Add a case for {property.PropertyType} in this test.");
        }
    }

    [Fact]
    public void HasSameSettings_CloneWithOtherId_True()
    {
        var job = new JobDefinition { Name = "Docs", Source = "a" };
        job.Include.Add("*.txt");

        Assert.True(job.HasSameSettings(job.Clone()));
    }

    [Theory]
    [MemberData(nameof(SettingsProperties))]
    public void HasSameSettings_OnePropertyChanged_False(string propertyName)
    {
        var job = new JobDefinition();
        var other = job.Clone();

        Change(other, propertyName);

        Assert.False(job.HasSameSettings(other));
        Assert.False(other.HasSameSettings(job));
    }

    // Settings that change what the preview shows; the others (name, deletion, transfers, bandwidth) only how the run goes.
    [Theory]
    [InlineData(nameof(JobDefinition.Source), false)]
    [InlineData(nameof(JobDefinition.Destination), false)]
    [InlineData(nameof(JobDefinition.Mode), false)]
    [InlineData(nameof(JobDefinition.Compare), false)]
    [InlineData(nameof(JobDefinition.Include), false)]
    [InlineData(nameof(JobDefinition.Exclude), false)]
    [InlineData(nameof(JobDefinition.ExcludeSystem), false)]
    [InlineData(nameof(JobDefinition.ExcludeTemp), false)]
    [InlineData(nameof(JobDefinition.ExcludeDev), false)]
    [InlineData(nameof(JobDefinition.Name), true)]
    [InlineData(nameof(JobDefinition.Deletion), true)]
    [InlineData(nameof(JobDefinition.BackupDir), true)]
    [InlineData(nameof(JobDefinition.Transfers), true)]
    [InlineData(nameof(JobDefinition.BwLimit), true)]
    public void HasSameComparison_OnePropertyChanged(string propertyName, bool expected)
    {
        var job = new JobDefinition();
        var other = job.Clone();

        Change(other, propertyName);

        Assert.Equal(expected, job.HasSameComparison(other));
    }

    [Fact]
    public void HasSameSettings_RuleOrderMatters()
    {
        var job = new JobDefinition();
        job.Include.AddRange(["a", "b"]);
        var other = new JobDefinition();
        other.Include.AddRange(["b", "a"]);

        Assert.False(job.HasSameSettings(other));
    }
}
