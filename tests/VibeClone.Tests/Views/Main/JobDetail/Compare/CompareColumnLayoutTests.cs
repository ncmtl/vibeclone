using System.Globalization;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareColumnLayoutTests
{
    private static readonly CompareColumnLayout Default = CompareColumnLayout.Default;

    // ------------------------------------------------------------------ Definitions

    [Fact]
    public void Default_Definitions()
    {
        Assert.Equal("*,70,120,24,116,*,70,120", Default.Definitions);
    }

    [Fact]
    public void Definitions_SameWidthsOnBothSides()
    {
        Assert.Equal("*,55,130,24,116,*,55,130", new CompareColumnLayout(55, 130).Definitions);
    }

    [Fact]
    public void Definitions_DecimalPointWhateverTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Assert.Equal("*,72.5,100,24,116,*,72.5,100", new CompareColumnLayout(72.5, 100).Definitions);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // ------------------------------------------------------------------ Resize

    [Theory]
    [InlineData(CompareColumn.Size, 30, 100, 120)]
    [InlineData(CompareColumn.Size, -20, 50, 120)]
    [InlineData(CompareColumn.Date, 45, 70, 165)]
    [InlineData(CompareColumn.Date, -25, 70, 95)]
    public void Resize_ChangesOnlyThatColumn(CompareColumn column, double widen, double size, double date)
    {
        Assert.Equal(new CompareColumnLayout(size, date), Default.Resize(column, widen, totalWidth: 0));
    }

    [Fact]
    public void Resize_RoundsToWholePixels()
    {
        Assert.Equal(83, Default.Resize(CompareColumn.Size, 12.6, 0).SizeWidth);
    }

    [Theory]
    [InlineData(CompareColumn.Size, CompareColumnLayout.MinSizeWidth)]
    [InlineData(CompareColumn.Date, CompareColumnLayout.MinDateWidth)]
    public void Resize_NotNarrowerThanMinimum(CompareColumn column, double min)
    {
        Assert.Equal(min, Default.Resize(column, -500, 0).Width(column));
    }

    [Fact]
    public void Resize_NotWiderThanMaximum()
    {
        Assert.Equal(CompareColumnLayout.MaxWidth, Default.Resize(CompareColumn.Date, 1000, 0).DateWidth);
    }

    [Fact]
    public void Resize_NameColumnsKeepTheirMinimum()
    {
        // Each side gets (1000 - 24 - 116) / 2 = 430 px: name ≥ 80 and date = 120 leave at most 230 for the size
        var layout = Default.Resize(CompareColumn.Size, 500, totalWidth: 1000);

        Assert.Equal(230, layout.SizeWidth);
    }

    [Fact]
    public void Resize_AlreadyTooWideForTheWindow_CanBeNarrowedButNotWidened()
    {
        // Widths from a wider window: names already below their minimum in a 600 px grid
        var layout = new CompareColumnLayout(200, 200);

        Assert.Equal(200, layout.Resize(CompareColumn.Size, 20, 600).SizeWidth);
        Assert.Equal(180, layout.Resize(CompareColumn.Size, -20, 600).SizeWidth);
    }

    [Fact]
    public void Resize_UnknownTotalWidth_OnlyBounds()
    {
        Assert.Equal(300, Default.Resize(CompareColumn.Size, 230, totalWidth: 0).SizeWidth);
    }

    // ------------------------------------------------------------------ Reset, saved widths

    [Fact]
    public void Reset_PutsBackDefaultWidthOfThatColumnOnly()
    {
        var layout = new CompareColumnLayout(150, 180);

        Assert.Equal(new CompareColumnLayout(70, 180), layout.Reset(CompareColumn.Size));
        Assert.Equal(new CompareColumnLayout(150, 120), layout.Reset(CompareColumn.Date));
    }

    [Fact]
    public void FromSaved_ValidWidthsKept()
    {
        Assert.Equal(new CompareColumnLayout(90, 140), CompareColumnLayout.FromSaved(90, 140));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FromSaved_UnsetOrInvalid_Default(double saved)
    {
        Assert.Equal(Default, CompareColumnLayout.FromSaved(saved, saved));
    }

    [Fact]
    public void FromSaved_OutOfBounds_Clamped()
    {
        Assert.Equal(new CompareColumnLayout(CompareColumnLayout.MinSizeWidth, CompareColumnLayout.MaxWidth),
            CompareColumnLayout.FromSaved(5, 5000));
    }
}
