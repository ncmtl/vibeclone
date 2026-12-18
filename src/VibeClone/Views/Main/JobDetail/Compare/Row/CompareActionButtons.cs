namespace VibeClone.Views.Main.JobDetail.Compare.Row;

/// <summary>
/// Display rules of the ← ○ → buttons of a CompareView row. Only the chosen action is shown at rest; the other
/// buttons appear when the pointer is over the row. Hidden buttons keep their place, so columns do not move.
/// </summary>
public static class CompareActionButtons
{
    /// <summary>Opacity of the buttons of a folder whose files have different actions (no button selected).</summary>
    public const double MixedOpacity = 0.4;

    /// <param name="isSelected">The button is the row's current action.</param>
    /// <param name="rowHasSelection">One of the row's buttons is selected (false: folder with mixed actions).</param>
    /// <param name="rowHovered">The pointer is over the row.</param>
    public static double Opacity(bool isSelected, bool rowHasSelection, bool rowHovered)
    {
        if (isSelected || rowHovered) return 1;
        // Nothing selected: show the choices dimmed rather than an empty cell.
        return rowHasSelection ? 0 : MixedOpacity;
    }

    /// <summary>A button can be clicked only when it can be seen.</summary>
    public static bool IsClickable(double opacity) => opacity > 0;
}
