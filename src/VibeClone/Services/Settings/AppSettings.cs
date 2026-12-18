using System;
using System.IO;

namespace VibeClone.Services.Settings;

/// <summary>Application settings (settings.json, next to jobs.json). Empty values mean "automatic".</summary>
public class AppSettings
{
    /// <summary>Default logs folder name, inside the data folder.</summary>
    public const string DefaultLogsFolderName = "logs";

    /// <summary>Language of the user interface ("en", "fr"); empty: the system's (see UiLanguage).</summary>
    public string Language { get; set; } = "";

    /// <summary>rclone executable chosen by the user; empty: found automatically (see RcloneLocator).</summary>
    public string RclonePath { get; set; } = "";

    /// <summary>Default number of log files kept per job.</summary>
    public const int DefaultLogsToKeep = 100;

    /// <summary>Folder for the run logs; empty: &lt;data folder&gt;\logs.</summary>
    public string LogsFolder { get; set; } = "";

    /// <summary>Log files kept per job, the most recent ones (older ones deleted after each run); 0: all kept.</summary>
    public int LogsToKeep { get; set; } = DefaultLogsToKeep;

    /// <summary>Width of the preview's "Taille" columns, as resized by the user; 0: default width.</summary>
    public double PreviewSizeColumnWidth { get; set; }

    /// <summary>Width of the preview's "Modified" columns, as resized by the user; 0: default width.</summary>
    public double PreviewDateColumnWidth { get; set; }

    /// <summary>Look for a newer version of VibeClone when it starts (quietly: only a version found is shown).</summary>
    public bool CheckUpdatesAtStartup { get; set; } = true;

    /// <summary>Main window at the last close (position, size, maximized or not); null: never saved, default placement.</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>Logs folder to use: <see cref="LogsFolder"/> if set (environment variables expanded), otherwise &lt;dataFolder&gt;\logs.</summary>
    public string ResolveLogsFolder(string dataFolder)
    {
        if (string.IsNullOrWhiteSpace(LogsFolder)) return Path.Combine(dataFolder, DefaultLogsFolderName);
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(LogsFolder.Trim()));
    }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}
