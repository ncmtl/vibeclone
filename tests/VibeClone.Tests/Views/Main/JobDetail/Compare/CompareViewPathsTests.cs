using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>Preview grid: source and destination paths above the grid.</summary>
public class CompareViewPathsTests : CompareViewTestBase
{
    [AvaloniaFact]
    public void Paths_ShownInFullAboveTheGrid()
    {
        Assert.True(_view.FindControl<Grid>("pnlComparePaths")!.IsVisible);
        Assert.Equal(@"C:\Docs", Shown("lblComparePathLeft"));
        Assert.Equal(@"D:\Docs", Shown("lblComparePathRight"));
        Assert.Equal("⇄", Shown("lblComparePathArrow"));
        Assert.Equal(TextWrapping.Wrap, _view.FindControl<TextBlock>("lblComparePathLeft")!.TextWrapping);
    }

    [AvaloniaFact]
    public void Paths_LongPathWrapsInsteadOfBeingCut()
    {
        const string longPath = @"C:\Users\alice\Documents\Documents\Alicia\Workspace\Projets personnels\Photos de famille\2026";
        _view.Show(new JobDefinition { Source = longPath, Destination = @"D:\Docs", Mode = SyncMode.Copy }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        var label = _view.FindControl<TextBlock>("lblComparePathLeft")!;
        Assert.Equal(longPath, Shown("lblComparePathLeft"));
        Assert.True(label.Bounds.Height > label.FontSize * 2, "The long path should take several lines.");
        Assert.Equal("→", Shown("lblComparePathArrow"));
    }

    [AvaloniaFact]
    public void Paths_MissingDestination_Placeholder()
    {
        _view.Show(new JobDefinition { Source = @"C:\Docs", Destination = "" }, RcloneMockData.Small(DateTime.Now));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Aucun chemin", Shown("lblComparePathRight"));
    }

    [AvaloniaFact]
    public void Clear_HidesPaths()
    {
        _view.Clear();

        Assert.False(_view.FindControl<Grid>("pnlComparePaths")!.IsVisible);
    }
}
