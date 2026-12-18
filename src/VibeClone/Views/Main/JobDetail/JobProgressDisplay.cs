using System;
using VibeClone.Localization;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>Texts of the progress bar at the bottom of the job details, for a run going on or stopped (that "Resume" goes on with).</summary>
public static class JobProgressDisplay
{
    /// <summary>Title of the progress bar: "Mirror running: C:\Docs → nas:docs", "Mirror stopped: …" once stopped.</summary>
    public static string Title(JobDefinition definition, bool running)
    {
        if (running)
            return string.Format(Strings.Progress_Running, JobDisplay.ModeLabel(definition.Mode), definition.Source, definition.Destination);
        // One text per mode: "arrêtée" or "arrêté" in French
        var text = definition.Mode switch
        {
            SyncMode.Copy => Strings.Progress_CopyStopped,
            SyncMode.Sync => Strings.Progress_MirrorStopped,
            _ => Strings.Progress_TwoWayStopped,
        };
        return string.Format(text, definition.Source, definition.Destination);
    }

    /// <summary>Statistics line under the progress bar: "320,0 Mo / 1,4 Go · 12,0 Mo/s · 4 transferts · reste ~2 min".</summary>
    public static string Stats(JobDefinition definition, RunStats stats)
    {
        var transfers = Plural.Format(definition.Transfers, Strings.Progress_TransfersOne, Strings.Progress_TransfersMany);
        var text = $"{StoppedStats(stats)} · {CompareFormat.Size((long)stats.BytesPerSecond)}/s · {transfers}";
        return stats.Eta is { } eta ? $"{text} · {string.Format(Strings.Progress_Left, Remaining(eta))}" : text;
    }

    /// <summary>Statistics line under the progress bar of a stopped run: "320,0 Mo / 1,4 Go".</summary>
    public static string StoppedStats(RunStats stats) => $"{CompareFormat.Size(stats.BytesDone)} / {CompareFormat.Size(stats.BytesTotal)}";

    /// <summary>Time left, rounded up: "~45 s" under a minute, "~3 min" otherwise.</summary>
    public static string Remaining(TimeSpan eta) =>
        eta.TotalSeconds < 60 ? $"~{Math.Max(1, (int)Math.Ceiling(eta.TotalSeconds))} s" : $"~{(int)Math.Ceiling(eta.TotalMinutes)} min";
}
