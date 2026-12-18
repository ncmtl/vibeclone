using System;
using System.Collections.Generic;

namespace VibeClone.Views.Main;

/// <summary>Place of an item of the job list, relative to the list (null in the lists below: hidden or not shown).</summary>
public readonly record struct JobItemSpan(double Top, double Height)
{
    public double Middle => Top + Height / 2;
    public double Bottom => Top + Height;
}

/// <summary>
/// Where a job of the sidebar goes when the user moves it: drag and drop, right-click menu or Alt+↑/↓. Indexes are
/// those of the whole list; jobs hidden by the search are skipped: a job moves past the next shown one.
/// </summary>
public static class JobListOrder
{
    /// <summary>How far (pixels) the pointer must move, button pressed, before a job is dragged rather than clicked.</summary>
    public const double DragThreshold = 6;

    /// <summary>Index the job at <paramref name="from"/> moves to one step up (before the previous shown job); null if it is the first shown.</summary>
    public static int? Up(IReadOnlyList<bool> visible, int from)
    {
        for (var i = from - 1; i >= 0; i--)
            if (visible[i]) return i;
        return null;
    }

    /// <summary>Index the job at <paramref name="from"/> moves to one step down (after the next shown job); null if it is the last shown.</summary>
    public static int? Down(IReadOnlyList<bool> visible, int from)
    {
        for (var i = from + 1; i < visible.Count; i++)
            if (visible[i]) return i;
        return null;
    }

    /// <summary>Index the job at <paramref name="from"/> moves to at the top of the list; null if it is already there.</summary>
    public static int? Top(int from) => from > 0 ? 0 : null;

    /// <summary>Index the job at <paramref name="from"/> moves to at the bottom of a list of <paramref name="count"/> jobs; null if it is already there.</summary>
    public static int? Bottom(int count, int from) => from < count - 1 ? count - 1 : null;

    /// <summary>
    /// Slot the pointer at <paramref name="y"/> points to while dragging: insert before the item of that index, i.e. the
    /// first shown item whose middle is below the pointer, otherwise after the last shown item. Hidden items are null.
    /// </summary>
    public static int DropSlot(IReadOnlyList<JobItemSpan?> items, double y)
    {
        var lastShown = -1;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not { } span) continue;
            if (y < span.Middle) return i;
            lastShown = i;
        }
        return lastShown + 1;
    }

    /// <summary>Index the job dragged from <paramref name="from"/> ends at when dropped in <paramref name="slot"/>; null if it does not move.</summary>
    public static int? DropTarget(int from, int slot)
    {
        var to = slot > from ? slot - 1 : slot;
        return to == from ? null : to;
    }

    /// <summary>
    /// Top of the see-through copy of the dragged job: under the pointer at <paramref name="y"/>, held where it was
    /// grabbed (<paramref name="grabOffset"/> below its top), kept inside a list <paramref name="listHeight"/> tall.
    /// </summary>
    public static double GhostTop(double y, double grabOffset, double ghostHeight, double listHeight) =>
        Math.Max(0, Math.Min(y - grabOffset, listHeight - ghostHeight));

    /// <summary>Where to draw the insertion line of <paramref name="slot"/>: top of its item, else bottom of the last shown item before it; null if none is shown.</summary>
    public static double? DropLineY(IReadOnlyList<JobItemSpan?> items, int slot)
    {
        if (slot < items.Count && items[slot] is { } span) return span.Top;
        for (var i = slot - 1; i >= 0; i--)
            if (items[i] is { } before) return before.Bottom;
        return null;
    }
}
