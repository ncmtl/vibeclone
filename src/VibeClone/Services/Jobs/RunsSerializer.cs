using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VibeClone.Services.Jobs;

/// <summary>Content of runs.json: the run states that could be read (by job Id), and the raw entries that could not.</summary>
public record RunsFileContent(Dictionary<Guid, JobRunState> Runs, JsonObject UnreadableEntries);

/// <summary>
/// Format of runs.json: { "Version": 3, "Runs": { "&lt;job Id&gt;": { run state }, … } }. Version 2 is still read: its
/// history of text lines is turned into records (see <see cref="LegacyRunHistory"/>).
/// </summary>
public static class RunsSerializer
{
    public const int CurrentVersion = 3;
    private const int OldestVersion = 2;

    /// <summary>
    /// Reads the content of runs.json. Entries that cannot be read are returned apart instead of failing the whole file.
    /// Throws JsonException if the text is not JSON, not a runs file or of an older unsupported version,
    /// FileTooNewException if its version is newer. <paramref name="today"/> (now by default) dates the history of
    /// a version 2 run state without a last run.
    /// </summary>
    public static RunsFileContent Parse(string json, string path, DateTime? today = null)
    {
        var content = new RunsFileContent(new(), new JsonObject());
        var root = JsonNode.Parse(json);
        if (root is null) return content;
        if (root is not JsonObject obj) throw new JsonException("Unexpected root in runs file.");
        var version = JobsSerializer.CheckVersion(obj, CurrentVersion, path, OldestVersion);
        var entries = obj["Runs"] as JsonObject;
        if (obj["Runs"] is not null && entries is null) throw new JsonException("\"Runs\" is not an object.");

        foreach (var (key, entry) in entries ?? new JsonObject())
        {
            if (entry is null) continue;   // no state: the job gets a fresh one
            try
            {
                if (!Guid.TryParse(key, out var id)) throw new JsonException($"Invalid job Id \"{key}\".");
                if (entry is not JsonObject state) throw new JsonException("A run state must be an object.");
                if (version == 2)
                {
                    state = (JsonObject)state.DeepClone();   // the unreadable entries keep their original text
                    LegacyRunHistory.Upgrade(state, today ?? DateTime.Now);
                }
                content.Runs[id] = state.Deserialize<JobRunState>(JobJson.Options)!;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                content.UnreadableEntries[key] = entry.DeepClone();
            }
        }
        return content;
    }

    public static string Serialize(IReadOnlyDictionary<Guid, JobRunState> runs)
    {
        var root = new JsonObject
        {
            ["Version"] = CurrentVersion,
            ["Runs"] = JsonSerializer.SerializeToNode(runs, JobJson.Options),
        };
        return root.ToJsonString(JobJson.Options);
    }
}
