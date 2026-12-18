using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using VibeClone.Rclone;

namespace VibeClone.Services.Jobs;

/// <summary>
/// Reads and writes jobs (by default in %APPDATA%\VibeClone, see ResolveDataFolder):
/// definitions in jobs.json, outcome of past runs in runs.json (keyed by job Id).
/// </summary>
public class JobStore
{
    /// <summary>Environment variable that overrides the data folder (e.g. to keep debug data apart).</summary>
    public const string DataFolderVariable = "VIBECLONE_DATA_DIR";

    /// <summary>The store used by the application.</summary>
    public static JobStore Default { get; } = new(ResolveDataFolder(
        Environment.GetEnvironmentVariable(DataFolderVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));

    /// <summary>
    /// Data folder: <paramref name="overrideValue"/> if set (environment variables such as %APPDATA% are
    /// expanded, relative paths are resolved against the current directory), otherwise &lt;appData&gt;\VibeClone.
    /// </summary>
    public static string ResolveDataFolder(string? overrideValue, string appDataPath)
    {
        if (string.IsNullOrWhiteSpace(overrideValue)) return Path.Combine(appDataPath, "VibeClone");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(overrideValue.Trim()));
    }

    public JobStore(string folderPath)
    {
        FolderPath = folderPath;
        FilePath = Path.Combine(folderPath, "jobs.json");
        RunsFilePath = Path.Combine(folderPath, "runs.json");
    }

    public string FolderPath { get; }

    /// <summary>Job definitions.</summary>
    public string FilePath { get; }

    /// <summary>Outcome of past runs (status, last run, history), keyed by job Id.</summary>
    public string RunsFilePath { get; }

    /// <summary>
    /// Working folder of "rclone bisync" for a bidirectional job (<see cref="SyncRequest.BisyncWorkDir"/>: its
    /// listings), in the data folder <paramref name="dataFolder"/>: bisync\&lt;job Id&gt;\&lt;pair&gt;, one folder per pair
    /// of paths (a short hash of the source and destination), so changing them starts over (first run, "--resync")
    /// rather than using the listings of other folders.
    /// </summary>
    public static string BisyncWorkDir(string dataFolder, Guid jobId, string source, string destination)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{source}\n{destination}"));
        return Path.Combine(BisyncFolder(dataFolder, jobId), Convert.ToHexStringLower(hash)[..12]);
    }

    private static string BisyncFolder(string dataFolder, Guid jobId) => Path.Combine(dataFolder, "bisync", jobId.ToString());

    /// <summary>
    /// Whether rclone bisync has completed a run of this bidirectional job with its current source and destination:
    /// its working folder holds a listing of the source (*.path1.lst; rclone keeps it once a run has succeeded). False
    /// for another mode, or when the folder cannot be read.
    /// </summary>
    public bool HasBisyncListings(JobDefinition job)
    {
        if (job.Mode != SyncMode.Bisync) return false;
        var workDir = BisyncWorkDir(FolderPath, job.Id, job.Source, job.Destination);
        try
        {
            // Not GetFiles("*.path1.lst"): Windows matches a 3-letter extension pattern with longer ones (.lst-err)
            return Directory.Exists(workDir)
                && Directory.EnumerateFiles(workDir).Any(f => f.EndsWith(".path1.lst", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Deletes the rclone bisync listings of a deleted job, if it has any (what cannot be deleted is left).</summary>
    public void DeleteBisyncWorkDirs(Guid jobId)
    {
        try
        {
            var folder = BisyncFolder(FolderPath, jobId);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Loads the jobs. Missing file: no jobs (jobs.json) or fresh run states (runs.json).
    /// Nothing that cannot be read is lost: a whole unreadable file is renamed alongside (jobs.unreadable-&lt;date&gt;.json),
    /// unreadable entries are saved alongside (jobs.skipped-&lt;date&gt;.json) and the other entries are loaded.
    /// Each case is reported in <see cref="JobLoadResult.Issues"/>.
    /// Throws IOException (FileTooNewException for a file from a newer version) or UnauthorizedAccessException
    /// if a file cannot be read; nothing is touched then.
    /// </summary>
    public JobLoadResult LoadAll()
    {
        // Read and parse both files before changing anything on disk.
        var jobsJson = ReadIfExists(FilePath);
        var runsJson = ReadIfExists(RunsFilePath);
        var jobsContent = TryParse(jobsJson, json => JobsSerializer.Parse(json, FilePath));
        var runsContent = TryParse(runsJson, json => RunsSerializer.Parse(json, RunsFilePath));

        var issues = new List<LoadIssue>();
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

        if (jobsJson is not null && jobsContent is null)
            issues.Add(new(LoadIssueKind.JobsFileUnreadable, MoveAside(FilePath, "unreadable", stamp)));
        else if (jobsContent is { UnreadableEntries.Count: > 0 } jc)
            issues.Add(new(LoadIssueKind.JobsSkipped,
                SaveAside(FilePath, stamp, new JsonArray(jc.UnreadableEntries.ToArray())), jc.UnreadableEntries.Count));

        if (runsJson is not null && runsContent is null)
            issues.Add(new(LoadIssueKind.RunsFileUnreadable, MoveAside(RunsFilePath, "unreadable", stamp)));
        else if (runsContent is { UnreadableEntries.Count: > 0 } rc)
            issues.Add(new(LoadIssueKind.RunsSkipped, SaveAside(RunsFilePath, stamp, rc.UnreadableEntries), rc.UnreadableEntries.Count));

        var runStates = runsContent?.Runs ?? new();
        var jobs = new List<BackupJob>();
        var seenIds = new HashSet<Guid>();
        foreach (var definition in jobsContent?.Jobs ?? [])
        {
            // Duplicate Id (file edited by hand): the copy gets its own Id, so it does not share the run state.
            if (!seenIds.Add(definition.Id))
            {
                definition.Id = Guid.NewGuid();
                seenIds.Add(definition.Id);
            }

            var runState = runStates.GetValueOrDefault(definition.Id) ?? new JobRunState();
            // The application was closed during a run.
            if (runState.Status == JobStatus.Running) runState.Status = JobStatus.Warning;
            jobs.Add(new BackupJob(definition, runState));
        }
        return new(jobs, issues);
    }

    /// <summary>
    /// Saves all jobs: definitions in jobs.json, run states in runs.json (jobs no longer present are dropped),
    /// in the current file format. Each file is written to a temporary file then replaced, so it is never left half-written.
    /// Throws IOException or UnauthorizedAccessException on failure.
    /// </summary>
    public void SaveAll(IEnumerable<BackupJob> jobs)
    {
        var list = jobs.ToList();
        var runStates = new Dictionary<Guid, JobRunState>();
        foreach (var job in list)
            runStates[job.Definition.Id] = job.RunState;

        Directory.CreateDirectory(FolderPath);
        Write(FilePath, JobsSerializer.Serialize(list.Select(j => j.Definition)));
        Write(RunsFilePath, RunsSerializer.Serialize(runStates));
    }

    private static string? ReadIfExists(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <summary>Parses the file content; null if there is no file or its content is not a valid file of this kind.</summary>
    private static T? TryParse<T>(string? json, Func<string, T> parse) where T : class
    {
        if (json is null) return null;
        try
        {
            return parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Renames a file that could not be read at all, so it is never overwritten. Returns the new path.</summary>
    private string MoveAside(string path, string label, string stamp)
    {
        var movedTo = Path.Combine(FolderPath, $"{Path.GetFileNameWithoutExtension(path)}.{label}-{stamp}.json");
        File.Move(path, movedTo);
        return movedTo;
    }

    /// <summary>Writes the entries that could not be read next to the file. Returns the path written.</summary>
    private string SaveAside(string path, string stamp, JsonNode entries)
    {
        var savedTo = Path.Combine(FolderPath, $"{Path.GetFileNameWithoutExtension(path)}.skipped-{stamp}.json");
        File.WriteAllText(savedTo, entries.ToJsonString(JobJson.Options));
        return savedTo;
    }

    private static void Write(string path, string content)
    {
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, content);
        File.Move(tempPath, path, overwrite: true);
    }
}
