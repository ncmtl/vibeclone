using System.Text.Json;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

public class JobsSerializerTests
{
    private static JobsFileContent Parse(string json) => JobsSerializer.Parse(json, "jobs.json");

    private static JobsFileContent ParseJobs(string jobsArray) =>
        Parse($$"""{ "Version": {{JobsSerializer.CurrentVersion}}, "Jobs": {{jobsArray}} }""");

    [Fact]
    public void SerializeParse_RoundTrip()
    {
        var job = new JobDefinition { Name = "Docs", Compare = CompareMode.SizeOnly };
        job.Exclude.Add("*.tmp");

        var content = Parse(JobsSerializer.Serialize([job]));

        var loaded = Assert.Single(content.Jobs);
        Assert.Empty(content.UnreadableEntries);
        Assert.Equal(job.Id, loaded.Id);
        Assert.Equal(CompareMode.SizeOnly, loaded.Compare);
        Assert.Equal(["*.tmp"], loaded.Exclude);
    }

    [Fact]
    public void Serialize_WritesVersion()
    {
        Assert.Contains($"\"Version\": {JobsSerializer.CurrentVersion}", JobsSerializer.Serialize([]));
    }

    [Fact]
    public void TextFilter_IsAnUnreadableEntry()
    {
        var content = ParseJobs("""[ { "Name": "A", "Include": "*.jpg" } ]""");

        Assert.Empty(content.Jobs);
        Assert.Single(content.UnreadableEntries);
    }

    [Fact]
    public void UnreadableEntries_AreKeptApart_OthersAreRead()
    {
        var content = ParseJobs("""[ { "Name": "A" }, { "Mode": 42.5 }, 12, { "Name": "B" } ]""");

        Assert.Equal(["A", "B"], content.Jobs.Select(j => j.Name));
        Assert.Equal(2, content.UnreadableEntries.Count);
    }

    [Fact]
    public void NullEntries_AreIgnored()
    {
        var content = ParseJobs("""[ null, { "Name": "A" } ]""");

        Assert.Single(content.Jobs);
        Assert.Empty(content.UnreadableEntries);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    [InlineData("""[ { "Name": "A" } ]""")]               // bare array (unversioned format, no longer supported)
    [InlineData("{}")]                                     // object without version
    [InlineData("""{ "Version": "deux" }""")]
    [InlineData("""{ "Version": 1, "Jobs": [] }""")]       // older version, no longer supported
    [InlineData("""{ "Version": 2, "Jobs": {} }""")]
    public void NotAJobsFile_Throws(string json)
    {
        Assert.ThrowsAny<JsonException>(() => Parse(json));
    }

    [Fact]
    public void NewerVersion_ThrowsFileTooNew()
    {
        var ex = Assert.Throws<FileTooNewException>(() => JobsSerializer.Parse("""{ "Version": 3, "Jobs": [] }""", @"C:\data\jobs.json"));

        Assert.Equal(3, ex.Version);
        Assert.Equal(@"C:\data\jobs.json", ex.FilePath);
        Assert.Contains("jobs.json", ex.Message);
    }
}
