using System;

namespace VibeClone.Views.Main.JobDetail;

/// <summary>
/// Spaces the refreshes of a run's log in the "Runs" tab: rclone may write hundreds of lines a second, and a text
/// box lays out its whole text each time it is given one. The log is shown at once when it was not shown for
/// <see cref="Interval"/>, otherwise after the rest of that wait. Times are elapsed times of one clock.
/// </summary>
public sealed class LogRefreshPacer(TimeSpan interval)
{
    // When the log was shown last (null: never).
    private TimeSpan? _shown;

    /// <summary>Shortest time between two refreshes.</summary>
    public TimeSpan Interval => interval;

    /// <summary>How long to wait, at <paramref name="now"/>, before showing the log again: zero to show it now.</summary>
    public TimeSpan Wait(TimeSpan now)
    {
        if (_shown is not { } shown || now < shown) return TimeSpan.Zero;
        var since = now - shown;
        return since < interval ? interval - since : TimeSpan.Zero;
    }

    /// <summary>The log was shown at <paramref name="now"/>.</summary>
    public void Shown(TimeSpan now) => _shown = now;
}
