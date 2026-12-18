using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main;

namespace VibeClone.Tests.Views.Main;

public class JobDisplayTests
{
    [Theory]
    [InlineData(SyncMode.Copy, "Copie")]
    [InlineData(SyncMode.Sync, "Miroir")]
    [InlineData(SyncMode.Bisync, "Bidirectionnel")]
    public void ModeLabel_OneLabelPerMode(SyncMode mode, string label)
    {
        Assert.Equal(label, JobDisplay.ModeLabel(mode));
    }

    [Theory]
    [InlineData(SyncMode.Copy, "→", "rclone copy")]
    [InlineData(SyncMode.Sync, "⇉", "rclone sync")]
    [InlineData(SyncMode.Bisync, "⇄", "rclone bisync")]
    public void ModeArrowAndDescription_OnePerMode(SyncMode mode, string arrow, string command)
    {
        Assert.Equal(arrow, JobDisplay.ModeArrow(mode));
        Assert.Contains(command, JobDisplay.ModeDescription(mode));
    }

    [Fact]
    public void CommandRequest_FilledPaths_AsTheyAre()
    {
        var def = new JobDefinition { Source = @"C:\Photos", Destination = "nas:photos", Mode = SyncMode.Sync, Transfers = 8 };

        var request = JobDisplay.CommandRequest(def);

        Assert.Equal(def.ToSyncRequest() with { Include = request.Include, Exclude = request.Exclude }, request);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("  ", null)]
    public void CommandRequest_MissingPaths_Placeholders(string source, string? destination)
    {
        var request = JobDisplay.CommandRequest(new JobDefinition { Source = source, Destination = destination ?? "" });

        Assert.Equal("<source>", request.Source);
        Assert.Equal("<destination>", request.Destination);
    }

    [Fact]
    public void CommandRequest_OnlyTheMissingPathReplaced()
    {
        var request = JobDisplay.CommandRequest(new JobDefinition { Source = @"C:\Photos" });

        Assert.Equal(@"C:\Photos", request.Source);
        Assert.Equal("<destination>", request.Destination);
    }

    [Fact]
    public void CopyName_AppendsCopySuffix()
    {
        Assert.Equal("Docs (copie)", JobDisplay.CopyName("Docs"));
        Assert.Equal("Nouveau job", JobDisplay.NewJobName);
    }

    [Fact]
    public void Ago_NoDate_Empty()
    {
        Assert.Equal("", JobDisplay.Ago(null));
    }

    [Theory]
    [InlineData(0, "à l'instant")]
    [InlineData(5, "il y a 5 min")]
    [InlineData(3 * 60 + 10, "il y a 3 h")]
    [InlineData(2 * 24 * 60 + 30, "il y a 2 j")]
    public void Ago_FormatsElapsedTime(int minutesAgo, string expected)
    {
        // +30 s so the test never lands exactly on a boundary while running
        var date = DateTime.Now.AddMinutes(-minutesAgo).AddSeconds(-30);

        Assert.Equal(expected, JobDisplay.Ago(date));
    }

    [Fact]
    public void StatusText_DependsOnStatus()
    {
        var lastRun = DateTime.Now.AddMinutes(-5).AddSeconds(-30);

        Assert.Equal("Jamais exécuté", JobDisplay.StatusText(new JobRunState()));
        Assert.Equal("En cours 42 %", JobDisplay.StatusText(new JobRunState { Status = JobStatus.Running, Progress = 42.4 }));
        Assert.Equal("Succès il y a 5 min", JobDisplay.StatusText(new JobRunState { Status = JobStatus.Success, LastRun = lastRun }));
        Assert.Equal("Échec il y a 5 min", JobDisplay.StatusText(new JobRunState { Status = JobStatus.Error, LastRun = lastRun }));
        Assert.Equal("Avertissement il y a 5 min", JobDisplay.StatusText(new JobRunState { Status = JobStatus.Warning, LastRun = lastRun }));
    }

    [Fact]
    public void StatusColor_DistinctColorPerStatus()
    {
        var colors = Enum.GetValues<JobStatus>().Select(JobDisplay.StatusColor).ToList();

        Assert.Equal(colors.Count, colors.Distinct().Count());
    }

    // ------------------------------------------------------------------ Paths

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PathText_NotSet_Placeholder(string? path)
    {
        Assert.Equal("Aucun chemin", JobDisplay.PathText(path));
        Assert.Equal("Aucun chemin", JobDisplay.WrappablePathText(path));
    }

    [Fact]
    public void PathText_Trimmed()
    {
        Assert.Equal(@"C:\Photos", JobDisplay.PathText(@"  C:\Photos "));
    }

    [Theory]
    [InlineData(@"C:\Users\alice\Photos de famille")]
    [InlineData(@"\\nas\backup\Documents")]
    [InlineData("nas:backup/photos")]
    public void WrappablePathText_ReadsAsThePath(string path)
    {
        var text = JobDisplay.WrappablePathText(path);

        Assert.Equal(path, text.Replace("\u2060", "").Replace("\u200B", ""));
    }

    [Fact]
    public void WrappablePathText_BreaksOnlyAfterSeparators()
    {
        var text = JobDisplay.WrappablePathText(@"C:\Users/alice");

        // Break allowed after each separator, forbidden before it and after the drive's colon.
        Assert.Equal("C:\u2060\u2060\\\u200BUsers\u2060/\u200Balice", text);
    }

    [Theory]
    [InlineData(0, 0, "0 job")]
    [InlineData(1, 0, "1 job")]
    [InlineData(3, 0, "3 jobs")]
    [InlineData(1, 1, "1 job · 1 en cours")]
    [InlineData(5, 2, "5 jobs · 2 en cours")]
    public void ListSummary_JobsThenRunning(int jobs, int running, string expected)
    {
        Assert.Equal(expected, JobDisplay.ListSummary(jobs, running));
    }
}
