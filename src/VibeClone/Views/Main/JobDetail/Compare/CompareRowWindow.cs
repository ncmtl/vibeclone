using System;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>
/// Virtualization of the preview grid: every row has the same height (<see cref="RowPitch"/>), so row i sits at
/// i × RowPitch and only the rows in the scrolled viewport, plus a margin of <see cref="Buffer"/> rows on each side
/// (no blank flash while scrolling), need to exist as controls.
/// </summary>
public static class CompareRowWindow
{
    /// <summary>Height of every row: 22 px of content + 2 × 1 px of padding.</summary>
    public const double RowPitch = 24;

    /// <summary>Rows built above and below the viewport.</summary>
    public const int Buffer = 10;

    /// <summary>Viewport height assumed before the first layout (no size known yet): enough rows to fill a screen.</summary>
    public const double DefaultViewportHeight = 1200;

    /// <summary>Height of the whole grid, what the scroll bar covers.</summary>
    public static double ExtentHeight(int rowCount) => rowCount * RowPitch;

    /// <summary>Top of a row in the grid.</summary>
    public static double Top(int index) => index * RowPitch;

    /// <summary>
    /// Rows to build, as a first index and a count (0 rows when there is none): those that cross the viewport
    /// [offset, offset + viewportHeight), widened by <see cref="Buffer"/> rows each way and kept within the rows.
    /// A viewport of 0 or less (before the first layout) counts as <see cref="DefaultViewportHeight"/>.
    /// </summary>
    public static (int First, int Count) Range(double offset, double viewportHeight, int rowCount)
    {
        if (rowCount <= 0) return (0, 0);
        if (viewportHeight <= 0 || !double.IsFinite(viewportHeight)) viewportHeight = DefaultViewportHeight;
        if (!double.IsFinite(offset) || offset < 0) offset = 0;

        var first = (int)Math.Floor(offset / RowPitch) - Buffer;
        var last = (int)Math.Ceiling((offset + viewportHeight) / RowPitch) - 1 + Buffer;
        first = Math.Clamp(first, 0, rowCount - 1);
        last = Math.Clamp(last, first, rowCount - 1);
        return (first, last - first + 1);
    }
}
