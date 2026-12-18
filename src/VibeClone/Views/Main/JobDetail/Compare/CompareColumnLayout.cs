using System;
using System.Globalization;

namespace VibeClone.Views.Main.JobDetail.Compare;

/// <summary>Columns of the preview grid whose width the user can change (the same on both sides).</summary>
public enum CompareColumn { Size, Date }

/// <summary>
/// Widths of the preview grid's columns: name, size, date | state | action | name, size, date.
/// The size and date columns have the same width on the source and destination sides, so both sides stay
/// comparable; the two name columns share what is left; the state and action columns are fixed (an icon, the 3 buttons).
/// </summary>
public sealed record CompareColumnLayout(double SizeWidth, double DateWidth)
{
    public const double DefaultSizeWidth = 70;
    public const double DefaultDateWidth = 120;
    public const double StateWidth = 24;
    public const double ActionWidth = 116;
    public const double MinSizeWidth = 40;
    public const double MinDateWidth = 60;
    public const double MaxWidth = 300;
    /// <summary>Narrowest the name columns get when another column is widened.</summary>
    public const double MinNameWidth = 80;

    public static CompareColumnLayout Default { get; } = new(DefaultSizeWidth, DefaultDateWidth);

    /// <summary>Layout from saved widths: 0 (never resized) or not a number → default width; out of bounds → clamped.</summary>
    public static CompareColumnLayout FromSaved(double sizeWidth, double dateWidth) => new(
        Restore(sizeWidth, DefaultSizeWidth, MinSizeWidth),
        Restore(dateWidth, DefaultDateWidth, MinDateWidth));

    private static double Restore(double saved, double defaultWidth, double min) =>
        double.IsFinite(saved) && saved > 0 ? Math.Clamp(saved, min, MaxWidth) : defaultWidth;

    /// <summary>Grid column definitions, for the header and every row.</summary>
    public string Definitions => string.Create(CultureInfo.InvariantCulture,
        $"*,{SizeWidth},{DateWidth},{StateWidth},{ActionWidth},*,{SizeWidth},{DateWidth}");

    public double Width(CompareColumn column) => column == CompareColumn.Size ? SizeWidth : DateWidth;

    /// <summary>
    /// Widens a column by <paramref name="widen"/> pixels (negative: narrows it), rounded to whole pixels and kept
    /// within its bounds. With the grid's <paramref name="totalWidth"/> known (&gt; 0), the name columns keep at least
    /// <see cref="MinNameWidth"/>; a column already too wide for that can still be narrowed.
    /// </summary>
    public CompareColumnLayout Resize(CompareColumn column, double widen, double totalWidth)
    {
        var current = Width(column);
        var min = column == CompareColumn.Size ? MinSizeWidth : MinDateWidth;
        var width = Math.Clamp(Math.Round(current + widen), min, MaxWidth);
        if (totalWidth > 0)
        {
            var other = Width(column == CompareColumn.Size ? CompareColumn.Date : CompareColumn.Size);
            var limit = Math.Floor((totalWidth - StateWidth - ActionWidth) / 2 - MinNameWidth - other);
            width = Math.Max(min, Math.Min(width, Math.Max(current, limit)));
        }
        return With(column, width);
    }

    /// <summary>Puts a column back to its default width.</summary>
    public CompareColumnLayout Reset(CompareColumn column) =>
        With(column, column == CompareColumn.Size ? DefaultSizeWidth : DefaultDateWidth);

    private CompareColumnLayout With(CompareColumn column, double width) =>
        column == CompareColumn.Size ? this with { SizeWidth = width } : this with { DateWidth = width };
}
