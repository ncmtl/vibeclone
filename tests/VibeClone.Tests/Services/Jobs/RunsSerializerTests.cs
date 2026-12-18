using System.Text.Json;
using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

public class RunsSerializerTests
{
    private static readonly DateTime Today = new(2026, 12, 12, 8, 0, 0);

    private static RunsFileContent Parse(string json) => RunsSerializer.Parse(json, "runs.json", Today);

    [Fact]
    public void SerializeParse_RoundTrip()
    {
        var id = Guid.NewGuid();
        var state = new JobRunState { Status = JobStatus.Error, LastRun = new DateTime(2026, 12, 8, 10, 0, 0) };
        state.History.Add(new JobRunRecord
        {
            Ended = new DateTime(2026, 12, 8, 10, 0, 0), Duration = TimeSpan.FromSeconds(95), Result = RunResult.Error,
            Files = 3, Bytes = 12_345, Percent = 42.5, ExitCode = 3, Message = "directory not found", LogFile = @"D:\logs\run.log",
        });
        state.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 7, 9, 0, 0), Result = RunResult.Success });

        var content = Parse(RunsSerializer.Serialize(new Dictionary<Guid, JobRunState> { [id] = state }));

        var loaded = Assert.Single(content.Runs);
        Assert.Equal(id, loaded.Key);
        Assert.Equal(JobStatus.Error, loaded.Value.Status);
        Assert.Equal(state.LastRun, loaded.Value.LastRun);
        Assert.Equal(state.History, loaded.Value.History);
        Assert.Empty(content.UnreadableEntries);
    }

    [Fact]
    public void Serialize_HistoryAsStructuredData_ResultAsText()
    {
        var state = new JobRunState();
        state.History.Add(new JobRunRecord { Ended = new DateTime(2026, 12, 8, 10, 0, 0), Result = RunResult.Interrupted, Files = 7, ExitCode = null });

        var json = RunsSerializer.Serialize(new Dictionary<Guid, JobRunState> { [Guid.NewGuid()] = state });

        Assert.Contains("\"Version\": 3", json);
        Assert.Contains("\"Result\": \"Interrupted\"", json);
        Assert.Contains("\"Files\": 7", json);
        Assert.Contains("\"ExitCode\": null", json);
    }

    [Fact]
    public void UnreadableEntries_AreKeptApart_OthersAreRead()
    {
        var good = Guid.NewGuid();
        var bad = Guid.NewGuid();
        var badHistory = Guid.NewGuid();

        var content = Parse($$"""
            { "Version": 3, "Runs": {
                "{{good}}": { "Status": "Success" },
                "{{bad}}": { "Status": "Bizarre" },
                "{{badHistory}}": { "History": [ "07/12 09:30|Erreur|8 s|injoignable" ] },
                "pas-un-guid": { "Status": "Success" },
                "{{Guid.NewGuid()}}": [ 1, 2 ] } }
            """);

        Assert.Equal([good], content.Runs.Keys);
        Assert.Equal(4, content.UnreadableEntries.Count);
        Assert.True(content.UnreadableEntries.ContainsKey(bad.ToString()));
        Assert.True(content.UnreadableEntries.ContainsKey(badHistory.ToString()));   // text history in version 3
        Assert.True(content.UnreadableEntries.ContainsKey("pas-un-guid"));
    }

    [Fact]
    public void NullEntries_AreIgnored()
    {
        var content = Parse($$"""{ "Version": 3, "Runs": { "{{Guid.NewGuid()}}": null } }""");

        Assert.Empty(content.Runs);
        Assert.Empty(content.UnreadableEntries);
    }

    // ------------------------------------------------------------------ Version 2

    [Fact]
    public void Version2_TextHistoryTurnedIntoRecords()
    {
        var id = Guid.NewGuid();

        var content = Parse($$"""
            { "Version": 2, "Runs": { "{{id}}": {
                "Status": "Error", "LastRun": "2026-12-07T09:30:12",
                "History": [
                  "07/12 09:30|Erreur|8 s|directory not found",
                  "06/12 09:30|Avertissement|2 min|terminé avec 3 erreurs",
                  "05/12 22:10|Interrompu|1 h 05|40 % effectué",
                  "04/12 08:00|Succès|—|terminé" ] } } }
            """);

        var state = content.Runs[id];
        Assert.Equal(JobStatus.Error, state.Status);
        Assert.Equal(
        [
            new JobRunRecord { Ended = new(2026, 12, 7, 9, 30, 0), Duration = TimeSpan.FromSeconds(8), Result = RunResult.Error, Message = "directory not found" },
            new JobRunRecord { Ended = new(2026, 12, 6, 9, 30, 0), Duration = TimeSpan.FromMinutes(2), Result = RunResult.Warning, Errors = 3, Percent = 100 },
            new JobRunRecord { Ended = new(2026, 12, 5, 22, 10, 0), Duration = new TimeSpan(1, 5, 0), Result = RunResult.Interrupted, Percent = 40 },
            new JobRunRecord { Ended = new(2026, 12, 4, 8, 0, 0), Result = RunResult.Success, Percent = 100 },
        ], state.History);
        Assert.All(state.History, r => { Assert.Null(r.Files); Assert.Null(r.Bytes); Assert.Null(r.ExitCode); });
        Assert.Empty(content.UnreadableEntries);
    }

    [Fact]
    public void Version2_YearFoundBackFromTheLastRun_AcrossNewYear()
    {
        var id = Guid.NewGuid();

        var content = Parse($$"""
            { "Version": 2, "Runs": { "{{id}}": {
                "LastRun": "2026-01-02T03:04:00",
                "History": [ "02/01 03:04|Succès|8 s|terminé", "31/12 23:00|Succès|8 s|terminé", "15/01 10:00|Succès|8 s|terminé" ] } } }
            """);

        Assert.Equal([new DateTime(2026, 1, 2, 3, 4, 0), new DateTime(2025, 12, 31, 23, 0, 0), new DateTime(2025, 1, 15, 10, 0, 0)],
            content.Runs[id].History.Select(r => r.Ended));
    }

    [Fact]
    public void Version2_NoLastRun_DatedFromToday()
    {
        var id = Guid.NewGuid();

        var content = Parse($$"""{ "Version": 2, "Runs": { "{{id}}": { "History": [ "20/12 10:00|Succès|8 s|terminé" ] } } }""");

        Assert.Equal(new DateTime(2025, 12, 20, 10, 0, 0), content.Runs[id].History.Single().Ended);   // later than today: last year
    }

    [Fact]
    public void Version2_UnreadableLinesDropped_OthersKept()
    {
        var id = Guid.NewGuid();

        var content = Parse($$"""
            { "Version": 2, "Runs": { "{{id}}": { "LastRun": "2026-12-07T09:30:00", "History": [
                "texte libre", "07/12 09:30", 42, null, "32/12 10:00|Succès", "06/12 09:30|Bizarre|5 jours|?" ] } } }
            """);

        var record = Assert.Single(content.Runs[id].History);
        Assert.Equal(new DateTime(2026, 12, 6, 9, 30, 0), record.Ended);
        Assert.Equal(RunResult.Warning, record.Result);   // unknown outcome
        Assert.Null(record.Duration);
    }

    [Fact]
    public void Version2_NoHistory_Read()
    {
        var id = Guid.NewGuid();

        var content = Parse($$"""{ "Version": 2, "Runs": { "{{id}}": { "Status": "Success" } } }""");

        Assert.Equal(JobStatus.Success, content.Runs[id].Status);
        Assert.Empty(content.Runs[id].History);
    }

    [Fact]
    public void Version2_UnreadableEntry_KeptAsWritten()
    {
        var bad = Guid.NewGuid();

        var content = Parse($$"""
            { "Version": 2, "Runs": { "{{bad}}": { "Status": "Bizarre", "History": [ "07/12 09:30|Erreur|8 s|injoignable" ] } } }
            """);

        Assert.Contains("07/12 09:30|Erreur|8 s|injoignable", content.UnreadableEntries[bad.ToString()]!.ToJsonString(JobJson.Options));
    }

    // ------------------------------------------------------------------ Not a runs file

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("""{ "Runs": {} }""")]                     // no version
    [InlineData("""{ "Version": 1, "Runs": {} }""")]       // older version, no longer supported
    [InlineData("42")]
    [InlineData("""{ "Version": "trois" }""")]
    [InlineData("""{ "Version": 3, "Runs": [] }""")]
    public void NotARunsFile_Throws(string json)
    {
        Assert.ThrowsAny<JsonException>(() => Parse(json));
    }

    [Fact]
    public void NewerVersion_ThrowsFileTooNew()
    {
        var ex = Assert.Throws<FileTooNewException>(() => Parse("""{ "Version": 4, "Runs": {} }"""));

        Assert.Equal(4, ex.Version);
    }
}
