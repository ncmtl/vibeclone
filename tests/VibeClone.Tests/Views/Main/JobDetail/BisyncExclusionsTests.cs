using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

public class BisyncExclusionsTests
{
    private static JobDefinition Job(SyncMode mode = SyncMode.Bisync, params string[] exclude)
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = mode, ExcludeSystem = true, ExcludeTemp = true, ExcludeDev = true };
        job.Exclude.AddRange(exclude);
        return job;
    }

    private static JobDefinition With(JobDefinition job, Action<JobDefinition> change)
    {
        var copy = job.Clone();
        change(copy);
        return copy;
    }

    [Fact]
    public void RulesRemoved_InTheirOrder()
    {
        var before = Job(exclude: ["*.jpg", "/Cache/**", "*.tmp"]);

        Assert.Equal(["*.jpg", "*.tmp"], BisyncExclusions.Removed(before, With(before, j => { j.Exclude.Clear(); j.Exclude.Add("/Cache/**"); })));
    }

    [Fact]
    public void BoxesUnchecked_TheirNames()
    {
        var before = Job();

        Assert.Equal(
            [BisyncExclusions.SystemBox, BisyncExclusions.TempBox, BisyncExclusions.DevBox],
            BisyncExclusions.Removed(before, With(before, j => j.ExcludeSystem = j.ExcludeTemp = j.ExcludeDev = false)));
    }

    [Fact]
    public void RulesThenBoxes()
    {
        var before = Job(exclude: ["*.jpg"]);

        Assert.Equal(["*.jpg", BisyncExclusions.DevBox],
            BisyncExclusions.Removed(before, With(before, j => { j.Exclude.Clear(); j.ExcludeDev = false; })));
    }

    [Fact]
    public void AddedReorderedOrCaseChanged()
    {
        var before = Job(exclude: ["*.jpg", "*.png"]);

        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => j.Exclude.Add("*.bak"))));
        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => j.Exclude.Reverse())));
        // rclone's rules are case-sensitive: "*.JPG" is another rule, "*.jpg" was removed
        Assert.Equal(["*.jpg"], BisyncExclusions.Removed(before, With(before, j => j.Exclude[0] = "*.JPG")));
    }

    [Fact]
    public void BlankRuleRemoved_Ignored()
    {
        var before = Job(exclude: ["*.jpg", " "]);

        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => j.Exclude.RemoveAt(1))));
    }

    [Theory]
    [InlineData(SyncMode.Copy, SyncMode.Copy)]
    [InlineData(SyncMode.Sync, SyncMode.Bisync)]
    [InlineData(SyncMode.Bisync, SyncMode.Sync)]
    public void NotBidirectionalBeforeAndAfter_Nothing(SyncMode beforeMode, SyncMode afterMode)
    {
        var before = Job(beforeMode, "*.jpg");

        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => { j.Mode = afterMode; j.Exclude.Clear(); })));
    }

    [Fact]
    public void OtherPaths_FirstRunAnyway_Nothing()
    {
        var before = Job(exclude: ["*.jpg"]);

        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => { j.Source = "c"; j.Exclude.Clear(); })));
        Assert.Empty(BisyncExclusions.Removed(before, With(before, j => { j.Destination = "c"; j.Exclude.Clear(); })));
    }
}
