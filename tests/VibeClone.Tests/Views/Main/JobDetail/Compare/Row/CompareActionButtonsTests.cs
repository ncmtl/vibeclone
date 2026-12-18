using VibeClone.Views.Main.JobDetail.Compare;
using VibeClone.Views.Main.JobDetail.Compare.Row;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare.Row;

public class CompareActionButtonsTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Selected_AlwaysShown(bool rowHasSelection, bool rowHovered)
    {
        Assert.Equal(1, CompareActionButtons.Opacity(isSelected: true, rowHasSelection, rowHovered));
    }

    [Fact]
    public void NotSelected_HiddenAtRest()
    {
        Assert.Equal(0, CompareActionButtons.Opacity(isSelected: false, rowHasSelection: true, rowHovered: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NotSelected_ShownWhenRowHovered(bool rowHasSelection)
    {
        Assert.Equal(1, CompareActionButtons.Opacity(isSelected: false, rowHasSelection, rowHovered: true));
    }

    [Fact]
    public void NothingSelected_DimmedAtRest()
    {
        Assert.Equal(CompareActionButtons.MixedOpacity, CompareActionButtons.Opacity(isSelected: false, rowHasSelection: false, rowHovered: false));
        Assert.InRange(CompareActionButtons.MixedOpacity, 0.01, 0.99);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(CompareActionButtons.MixedOpacity, true)]
    [InlineData(1, true)]
    public void IsClickable_OnlyWhenVisible(double opacity, bool expected)
    {
        Assert.Equal(expected, CompareActionButtons.IsClickable(opacity));
    }
}
