using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using VibeClone.Services.Jobs;

namespace VibeClone.Services.Settings;

/// <summary>
/// Format of settings.json: { "Version": 1, "Language": "fr", "RclonePath": "...", "LogsFolder": "...", "LogsToKeep": 100, "PreviewSizeColumnWidth": 0,
/// "PreviewDateColumnWidth": 0, "Window": { "X": 100, "Y": 80, "Width": 1200, "Height": 760, "Mode": "Normal" } }
/// ("Window" only once saved).
/// </summary>
public static class SettingsSerializer
{
    public const int CurrentVersion = 1;

    /// <summary>
    /// Reads the content of settings.json. Missing properties keep their default value.
    /// Throws JsonException if the text is not a settings file or of an older unsupported version,
    /// FileTooNewException if its version is newer.
    /// </summary>
    public static AppSettings Parse(string json, string path)
    {
        var root = JsonNode.Parse(json);
        if (root is null) return new AppSettings();
        if (root is not JsonObject obj) throw new JsonException("Unexpected root in settings file.");
        JobsSerializer.CheckVersion(obj, CurrentVersion, path);
        return new AppSettings
        {
            Language = ReadString(obj, nameof(AppSettings.Language)),
            RclonePath = ReadString(obj, nameof(AppSettings.RclonePath)),
            LogsFolder = ReadString(obj, nameof(AppSettings.LogsFolder)),
            LogsToKeep = ReadCount(obj, nameof(AppSettings.LogsToKeep), AppSettings.DefaultLogsToKeep),
            PreviewSizeColumnWidth = ReadNumber(obj, nameof(AppSettings.PreviewSizeColumnWidth)),
            PreviewDateColumnWidth = ReadNumber(obj, nameof(AppSettings.PreviewDateColumnWidth)),
            CheckUpdatesAtStartup = ReadBool(obj, nameof(AppSettings.CheckUpdatesAtStartup), missing: true),
            Window = ReadWindow(obj),
        };
    }

    /// <summary>"Window": { "X": 100, "Y": 80, "Width": 1200, "Height": 760, "Mode": "Maximized" }, null if missing.</summary>
    private static WindowPlacement? ReadWindow(JsonObject obj)
    {
        switch (obj[nameof(AppSettings.Window)])
        {
            case null:
                return null;
            case JsonObject window:
                var mode = ReadString(window, nameof(WindowPlacement.Mode));
                return new WindowPlacement(
                    (int)ReadNumber(window, nameof(WindowPlacement.X)), (int)ReadNumber(window, nameof(WindowPlacement.Y)),
                    ReadNumber(window, nameof(WindowPlacement.Width)), ReadNumber(window, nameof(WindowPlacement.Height)),
                    mode == "" ? WindowMode.Normal
                        : Enum.TryParse<WindowMode>(mode, out var m) && Enum.IsDefined(m) && !int.TryParse(mode, out _) ? m
                        : throw new JsonException($"Unknown window mode \"{mode}\"."));
            default:
                throw new JsonException("\"Window\" is not an object.");
        }
    }

    public static string Serialize(AppSettings settings)
    {
        var root = new JsonObject
        {
            ["Version"] = CurrentVersion,
            [nameof(AppSettings.Language)] = settings.Language,
            [nameof(AppSettings.RclonePath)] = settings.RclonePath,
            [nameof(AppSettings.LogsFolder)] = settings.LogsFolder,
            [nameof(AppSettings.LogsToKeep)] = settings.LogsToKeep,
            [nameof(AppSettings.PreviewSizeColumnWidth)] = settings.PreviewSizeColumnWidth,
            [nameof(AppSettings.PreviewDateColumnWidth)] = settings.PreviewDateColumnWidth,
            [nameof(AppSettings.CheckUpdatesAtStartup)] = settings.CheckUpdatesAtStartup,
        };
        if (settings.Window is { } window)
            root[nameof(AppSettings.Window)] = new JsonObject
            {
                [nameof(WindowPlacement.X)] = window.X,
                [nameof(WindowPlacement.Y)] = window.Y,
                [nameof(WindowPlacement.Width)] = window.Width,
                [nameof(WindowPlacement.Height)] = window.Height,
                [nameof(WindowPlacement.Mode)] = window.Mode.ToString(),
            };
        return root.ToJsonString(JobJson.Options);
    }

    private static string ReadString(JsonObject obj, string name) => obj[name] switch
    {
        null => "",
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => throw new JsonException($"\"{name}\" is not a string."),
    };

    /// <summary>A whole number, 0 or more; <paramref name="missing"/> when the property is not there.</summary>
    private static int ReadCount(JsonObject obj, string name, int missing) => obj[name] switch
    {
        null => missing,
        JsonValue v when v.TryGetValue<int>(out var n) && n >= 0 => n,
        _ => throw new JsonException($"\"{name}\" is not a whole number of 0 or more."),
    };

    private static bool ReadBool(JsonObject obj, string name, bool missing) => obj[name] switch
    {
        null => missing,
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        _ => throw new JsonException($"\"{name}\" is not true or false."),
    };

    private static double ReadNumber(JsonObject obj, string name) => obj[name] switch
    {
        null => 0,
        JsonValue v when v.TryGetValue<double>(out var d) => d,
        _ => throw new JsonException($"\"{name}\" is not a number."),
    };
}
