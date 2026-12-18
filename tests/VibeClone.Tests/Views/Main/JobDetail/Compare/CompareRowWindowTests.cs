using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareRowWindowTests
{
    private const double Pitch = CompareRowWindow.RowPitch;
    private const int Buffer = CompareRowWindow.Buffer;

    [Fact]
    public void ExtentAndTop_RowCountTimesPitch()
    {
        Assert.Equal(0, CompareRowWindow.ExtentHeight(0));
        Assert.Equal(5000 * Pitch, CompareRowWindow.ExtentHeight(5000));
        Assert.Equal(3 * Pitch, CompareRowWindow.Top(3));
    }

    [Fact]
    public void Range_AtTheTop_ViewportPlusBufferBelow()
    {
        // 10 rows fit in the viewport: rows 0..9, plus the buffer below
        Assert.Equal((0, 10 + Buffer), CompareRowWindow.Range(0, 10 * Pitch, 1000));
    }

    [Fact]
    public void Range_InTheMiddle_BufferOnBothSides()
    {
        // Offset at row 500, 10 rows visible: 500..509, widened by the buffer each way
        Assert.Equal((500 - Buffer, 10 + 2 * Buffer), CompareRowWindow.Range(500 * Pitch, 10 * Pitch, 1000));
    }

    [Fact]
    public void Range_PartlyVisibleRows_Included()
    {
        // From the middle of row 100 to the middle of row 105: rows 100..105
        var (first, count) = CompareRowWindow.Range(100.5 * Pitch, 5 * Pitch, 1000);

        Assert.Equal(100 - Buffer, first);
        Assert.Equal(6 + 2 * Buffer, count);
    }

    [Fact]
    public void Range_AtTheEnd_StopsAtTheLastRow()
    {
        var (first, count) = CompareRowWindow.Range(990 * Pitch, 10 * Pitch, 1000);

        Assert.Equal(990 - Buffer, first);
        Assert.Equal(999, first + count - 1);
    }

    [Fact]
    public void Range_FewerRowsThanTheViewport_AllOfThem()
    {
        Assert.Equal((0, 7), CompareRowWindow.Range(0, 900, 7));
    }

    [Fact]
    public void Range_NoRows_Empty()
    {
        Assert.Equal((0, 0), CompareRowWindow.Range(0, 900, 0));
    }

    [Fact]
    public void Range_OffsetPastTheEnd_LastRowsKept()
    {
        // The list shrank (filter, fold) before the scroll offset was clamped
        var (first, count) = CompareRowWindow.Range(5000 * Pitch, 10 * Pitch, 20);

        Assert.Equal(19, first + count - 1);
        Assert.True(count >= 1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void Range_ViewportUnknown_DefaultHeight(double viewport)
    {
        var expected = (int)(CompareRowWindow.DefaultViewportHeight / Pitch) + Buffer;

        Assert.Equal((0, expected), CompareRowWindow.Range(0, viewport, 10_000));
    }

    [Theory]
    [InlineData(-100)]
    [InlineData(double.NaN)]
    public void Range_BadOffset_FromTheTop(double offset)
    {
        Assert.Equal((0, 10 + Buffer), CompareRowWindow.Range(offset, 10 * Pitch, 1000));
    }
}
