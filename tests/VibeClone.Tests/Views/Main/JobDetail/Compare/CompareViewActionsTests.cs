using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: the ← ○ → action buttons of the rows (shown on hover, chosen action).</summary>
public class CompareViewActionsTests : CompareViewTestBase
{
    protected override SyncMode Mode => SyncMode.Sync;

    [AvaloniaFact]
    public void AtRest_OnlyChosenActionShown()
    {
        MoveMouseAway();

        // notes.md is newer in the source: copied to the destination (→) by default.
        var buttons = ActionButtons(Row("notes.md"));
        Assert.Equal([0, 0, 1], buttons.Select(b => b.Opacity));
        Assert.Equal([false, false, true], buttons.Select(b => b.IsHitTestVisible));
    }

    [AvaloniaFact]
    public void RowHovered_AllActionsShown_ThenHiddenAgain()
    {
        var row = Row("notes.md");

        MoveMouseTo(row);
        Assert.All(ActionButtons(row), b => Assert.Equal(1, b.Opacity));
        Assert.All(ActionButtons(row), b => Assert.True(b.IsHitTestVisible));

        MoveMouseAway();
        Assert.Equal([0, 0, 1], ActionButtons(row).Select(b => b.Opacity));
    }

    [AvaloniaFact]
    public void HoveringARow_DoesNotShowOtherRows()
    {
        MoveMouseTo(Row("notes.md"));

        Assert.Equal(0, ActionButtons(Row("maquette.png"))[0].Opacity);
    }

    [AvaloniaFact]
    public void ClickAnotherAction_RowKeepsChoicesWhileHovered()
    {
        MoveMouseTo(Row("notes.md"));

        ActionButtons(Row("notes.md"))[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        // The row was redrawn under the mouse: ← is now the chosen action, the others still shown.
        var buttons = ActionButtons(Row("notes.md"));
        Assert.Equal(FontWeight.Bold,buttons[0].FontWeight);
        Assert.All(buttons, b => Assert.Equal(1, b.Opacity));

        MoveMouseAway();
        Assert.Equal([1, 0, 0], ActionButtons(Row("notes.md")).Select(b => b.Opacity));
    }

    [AvaloniaFact]
    public void FolderWithMixedActions_ChoicesDimmedAtRest()
    {
        // Notes/: réunions.md skipped, todo.txt copied to the destination: no single action.
        ActionButtons(Row("réunions.md"))[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        MoveMouseAway();

        Assert.All(ActionButtons(Row("Notes/")), b => Assert.Equal(CompareActionButtons.MixedOpacity, b.Opacity));
    }

    [AvaloniaFact]
    public void ActionButtons_FitTheActionColumn()
    {
        var buttons = ActionButtons(Row("notes.md"));
        var panel = (StackPanel)buttons[0].Parent!;

        Assert.True(panel.Bounds.Width <= 116, $"Action buttons are {panel.Bounds.Width} px wide.");
    }
}
