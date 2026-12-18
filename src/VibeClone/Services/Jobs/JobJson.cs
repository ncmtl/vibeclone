using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VibeClone.Services.Jobs;

/// <summary>JSON settings shared by jobs.json and runs.json.</summary>
public static class JobJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        // Local files meant to be human-readable: accents are not escaped ("é" rather than "é").
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        // Populates collections without a setter (JobRunState.History, JobDefinition.Include/Exclude) instead of ignoring them.
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        Converters = { new JsonStringEnumConverter() },
    };
}
