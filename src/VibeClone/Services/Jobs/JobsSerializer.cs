using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VibeClone.Services.Jobs;

/// <summary>Content of jobs.json: the job definitions that could be read, and the raw entries that could not.</summary>
public record JobsFileContent(List<JobDefinition> Jobs, List<JsonNode?> UnreadableEntries);

/// <summary>Format of jobs.json: { "Version": 2, "Jobs": [ ... ] }.</summary>
public static class JobsSerializer
{
    public const int CurrentVersion = 2;

    /// <summary>
    /// Reads the content of jobs.json. Entries that cannot be read are returned apart instead of failing the whole file.
    /// Throws JsonException if the text is not JSON, not a jobs file or of an older unsupported version,
    /// FileTooNewException if its version is newer.
    /// </summary>
    public static JobsFileContent Parse(string json, string path)
    {
        var content = new JobsFileContent(new(), new());
        var root = JsonNode.Parse(json);
        if (root is null) return content;
        if (root is not JsonObject obj) throw new JsonException("Unexpected root in jobs file.");
        CheckVersion(obj, CurrentVersion, path);
        var entries = obj["Jobs"] as JsonArray;
        if (obj["Jobs"] is not null && entries is null) throw new JsonException("\"Jobs\" is not an array.");

        foreach (var entry in entries ?? new JsonArray())
        {
            if (entry is null) continue;
            try
            {
                if (entry is not JsonObject) throw new JsonException("A job must be an object.");
                content.Jobs.Add(entry.Deserialize<JobDefinition>(JobJson.Options)!);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                content.UnreadableEntries.Add(entry.DeepClone());
            }
        }
        return content;
    }

    public static string Serialize(IEnumerable<JobDefinition> jobs)
    {
        var root = new JsonObject
        {
            ["Version"] = CurrentVersion,
            ["Jobs"] = JsonSerializer.SerializeToNode(jobs.ToList(), JobJson.Options),
        };
        return root.ToJsonString(JobJson.Options);
    }

    /// <summary>
    /// Checks the "Version" property and returns it: newer → FileTooNewException; missing, invalid or older than
    /// <paramref name="oldestVersion"/> (the current one by default) → JsonException (those formats are not supported).
    /// </summary>
    internal static int CheckVersion(JsonObject obj, int currentVersion, string path, int? oldestVersion = null)
    {
        if (obj["Version"] is not JsonValue value || !value.TryGetValue<int>(out var version))
            throw new JsonException("Missing or invalid \"Version\".");
        if (version > currentVersion) throw new FileTooNewException(path, version);
        if (version < (oldestVersion ?? currentVersion)) throw new JsonException($"Unsupported version {version}.");
        return version;
    }
}
