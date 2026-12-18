using System;
using Avalonia.Controls;
using Avalonia.Media;

namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// Thin progress bar of a slow transfer on a row: a faint track and a fill in the action's color. Drawn with two
/// star columns rather than the theme's ProgressBar, which shows no fill at this height.
/// </summary>
public class CompareTransferBar : Grid
{
    private readonly Border _fill;
    private double _fraction;

    public CompareTransferBar(Color color)
    {
        ColumnDefinitions = new ColumnDefinitions("0*,1*");
        Background = new SolidColorBrush(color, 0.25);
        _fill = new Border { Background = new SolidColorBrush(color) };
        Children.Add(_fill);
    }

    /// <summary>Part filled, 0 to 1 (clamped).</summary>
    public double Fraction
    {
        get => _fraction;
        set
        {
            _fraction = Math.Clamp(value, 0, 1);
            ColumnDefinitions[0].Width = new GridLength(_fraction, GridUnitType.Star);
            ColumnDefinitions[1].Width = new GridLength(1 - _fraction, GridUnitType.Star);
        }
    }

    /// <summary>Color of the fill (the action's).</summary>
    public Color Color => ((ISolidColorBrush)_fill.Background!).Color;
}
