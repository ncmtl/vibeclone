using System;
using System.IO;
using System.Text.Json;
using VibeClone.Services.Jobs;

namespace VibeClone.Services.Settings;

/// <summary>Settings read from settings.json; <see cref="MovedAsideTo"/> is set if an unreadable file was renamed.</summary>
public record SettingsLoadResult(AppSettings Settings, string? MovedAsideTo = null);

/// <summary>Reads and writes settings.json in the data folder (the same folder as jobs.json).</summary>
public class SettingsStore
{
    /// <summary>The store used by the application.</summary>
    public static SettingsStore Default { get; } = new(JobStore.Default.FolderPath);

    public SettingsStore(string folderPath)
    {
        FolderPath = folderPath;
        FilePath = Path.Combine(folderPath, "settings.json");
    }

    public string FolderPath { get; }

    public string FilePath { get; }

    /// <summary>
    /// Loads the settings. Missing file: default settings. Unreadable file: renamed alongside
    /// (settings.unreadable-&lt;date&gt;.json) and default settings returned.
    /// Throws IOException (FileTooNewException for a file from a newer version) or UnauthorizedAccessException
    /// if the file cannot be read; nothing is touched then.
    /// </summary>
    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath)) return new(new AppSettings());
        var json = File.ReadAllText(FilePath);
        try
        {
            return new(SettingsSerializer.Parse(json, FilePath));
        }
        catch (JsonException)
        {
            var movedTo = Path.Combine(FolderPath, $"settings.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(FilePath, movedTo);
            return new(new AppSettings(), movedTo);
        }
    }

    /// <summary>
    /// The language chosen, read before any view exists. Any problem with the file gives the automatic language and
    /// leaves the file as it is: <see cref="Load"/>, called later, deals with it and reports it.
    /// </summary>
    public string ReadLanguage()
    {
        try
        {
            return File.Exists(FilePath) ? SettingsSerializer.Parse(File.ReadAllText(FilePath), FilePath).Language : "";
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>
    /// Saves the settings through a temporary file, so the file is never left half-written.
    /// Throws IOException or UnauthorizedAccessException on failure.
    /// </summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(FolderPath);
        var tempPath = FilePath + ".tmp";
        File.WriteAllText(tempPath, SettingsSerializer.Serialize(settings));
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
