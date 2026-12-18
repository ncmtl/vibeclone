using VibeClone.Localization;

namespace VibeClone.Views.Main.Messages;

/// <summary>Messages shown when a run's log file or the logs folder of a job cannot be opened or read.</summary>
public static class LogMessages
{
    public static (string Heading, string Message) FileMissing(string path) =>
        (Strings.Log_FileMissingHeading, string.Format(Strings.Log_FileMissing, path));

    public static (string Heading, string Message) FolderMissing(string folder) =>
        (Strings.Log_FolderMissingHeading, string.Format(Strings.Log_FolderMissing, folder));

    // ------------------------------------------------------------------ In the log panel, instead of a run's log

    public static string NoFile => Strings.Log_NoFile;

    /// <summary>While a log file takes time to be read (large, or on a slow network drive).</summary>
    public static string Reading => Strings.Log_Reading;

    public static string FileMissingInPanel(string path) => string.Format(Strings.Log_FileMissingInPanel, path);

    public static string NotRead(string path, string error) => string.Format(Strings.Log_NotRead, path, error);

    public static (string Heading, string Message) NotOpened(string path, string error) =>
        (Strings.Log_NotOpenedHeading, string.Format(Strings.Log_NotOpened, path, error));
}
