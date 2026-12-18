using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VibeClone.Services.Logs;

/// <summary>
/// Deletes the old log files of a job: in its folder (<see cref="RunLogFile.JobFolder"/>), only the most recent
/// <c>keep</c> ".log" files stay (by last write time, then name). Other files are never touched. Never throws: a file
/// that cannot be deleted (open, read-only…) stays, and the next cleanup tries again.
/// </summary>
public static class LogCleanup
{
    /// <summary>
    /// Keeps the <paramref name="keep"/> most recent log files of the job (0 or less: keeps them all); returns the
    /// files deleted.
    /// </summary>
    public static IReadOnlyList<string> KeepLatest(string logsFolder, Guid jobId, int keep)
    {
        var folder = RunLogFile.JobFolder(logsFolder, jobId);
        if (keep <= 0 || !Directory.Exists(folder)) return [];
        List<FileInfo> files;
        try
        {
            files = new DirectoryInfo(folder).GetFiles("*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        var deleted = new List<string>();
        foreach (var file in files.Skip(keep))
        {
            try
            {
                file.Delete();
                deleted.Add(file.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still in use or protected: left for the next cleanup
            }
        }
        return deleted;
    }
}
