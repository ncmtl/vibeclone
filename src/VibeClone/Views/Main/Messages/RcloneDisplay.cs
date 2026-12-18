using System;
using VibeClone.Localization;
using VibeClone.Rclone;

namespace VibeClone.Views.Main.Messages;

/// <summary>Texts describing the rclone status (sidebar, settings screen, error messages), shared by the views of Main.</summary>
public static class RcloneDisplay
{
    public const string DownloadUrl = "https://rclone.org/downloads/";

    /// <summary>"v1.68.2" (or "v1.68" without a patch number).</summary>
    public static string VersionText(Version version) => "v" + version.ToString(version.Build >= 0 ? 3 : 2);

    /// <summary>One-line status; null info: the check is still running.</summary>
    public static string Summary(RcloneInfo? info) => info?.State switch
    {
        null => Strings.Rclone_SummaryChecking,
        RcloneState.Ready => string.Format(Strings.Rclone_SummaryReady, VersionText(info.Version!)),
        RcloneState.NotFound => Strings.Rclone_NotFoundHeading,
        RcloneState.TooOld => string.Format(Strings.Rclone_SummaryTooOld, VersionText(info.Version!)),
        _ => Strings.Rclone_UnusableHeading,
    };

    /// <summary>Heading and text of the message explaining why rclone cannot be used; null if it is ready (or still being checked).</summary>
    public static (string Heading, string Message)? Problem(RcloneInfo? info)
    {
        if (info is null || info.IsReady) return null;
        return info.State switch
        {
            RcloneState.NotFound when info.IsConfigured =>
                (Strings.Rclone_NotFoundHeading, string.Format(Strings.Rclone_ConfiguredNotFound, info.Path)),
            RcloneState.NotFound => (Strings.Rclone_NotFoundHeading, string.Format(Strings.Rclone_NotFound, DownloadUrl)),
            RcloneState.TooOld => (Strings.Rclone_TooOldHeading, string.Format(Strings.Rclone_TooOld,
                VersionText(info.RequiredVersion!), VersionText(info.Version!), info.Path, DownloadUrl)),
            _ => (Strings.Rclone_UnusableHeading, string.Format(Strings.Rclone_Unusable, info.Path, FailureText(info))),
        };
    }

    /// <summary>Why "rclone version" failed.</summary>
    public static string FailureText(RcloneInfo info) => info.Failure switch
    {
        RcloneFailure.StartFailed => string.Format(Strings.Rclone_FailureStart, info.Detail),
        RcloneFailure.Timeout => Strings.Rclone_FailureTimeout,
        RcloneFailure.ExitCode => string.Format(Strings.Rclone_FailureExitCode, info.Detail),
        RcloneFailure.UnrecognizedOutput => info.Detail is null
            ? Strings.Rclone_FailureNoAnswer
            : string.Format(Strings.Rclone_FailureUnrecognized, info.Detail),
        _ => Strings.Rclone_FailureUnknown,
    };

    // ------------------------------------------------------------------ Simulation (VIBECLONE_RCLONE=mock)

    /// <summary>Note under the job list while rclone is simulated.</summary>
    public static string MockNote => Strings.Rclone_MockNote;

    public static string MockTip => Strings.Rclone_MockTip;

    /// <summary>Note in the rclone section of the settings while rclone is simulated.</summary>
    public static string SettingsMockNote => Strings.Rclone_SettingsMockNote;

    // ------------------------------------------------------------------ Not available yet with the real rclone

    public static (string Heading, string Message) PreviewUnavailable =>
        (Strings.Rclone_PreviewUnavailableHeading, Strings.Rclone_PreviewUnavailable);

    /// <summary>Message when rclone could not compare the job's source and destination (<paramref name="reason"/>: why, from rclone).</summary>
    public static (string Heading, string Message) PreviewFailed(string reason) => (Strings.Rclone_PreviewFailedHeading, reason);

    public static (string Heading, string Message) RunUnavailable =>
        (Strings.Rclone_RunUnavailableHeading, Strings.Rclone_RunUnavailable);

    /// <summary>Status line of the settings dialog: version and path, or the problem.</summary>
    public static string SettingsStatus(RcloneInfo? info)
    {
        if (info is null) return Strings.Rclone_StatusChecking;
        return info.State switch
        {
            RcloneState.Ready when info.IsConfigured || info.Path is null =>
                string.Format(Strings.Rclone_StatusReady, VersionText(info.Version!)),
            RcloneState.Ready => string.Format(Strings.Rclone_StatusFoundAutomatically, VersionText(info.Version!), info.Path),
            RcloneState.NotFound when info.IsConfigured => Strings.Rclone_StatusFileMissing,
            RcloneState.NotFound => Strings.Rclone_StatusNotFound,
            RcloneState.TooOld => string.Format(Strings.Rclone_StatusTooOld,
                VersionText(info.Version!), VersionText(info.RequiredVersion!), info.Path),
            _ => $"✕ {FailureText(info)}\n{info.Path}",
        };
    }
}
