using VibeClone.Views.Main;

namespace VibeClone.Tests.Views.Main;

public class JobListOrderTests
{
    private static readonly bool[] AllShown = [true, true, true, true];

    // ------------------------------------------------------------------ Up / Down

    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 2)]
    public void Up_BeforeThePreviousJob(int from, int expected)
    {
        Assert.Equal(expected, JobListOrder.Up(AllShown, from));
    }

    [Fact]
    public void Up_First_Nowhere()
    {
        Assert.Null(JobListOrder.Up(AllShown, 0));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    public void Down_AfterTheNextJob(int from, int expected)
    {
        Assert.Equal(expected, JobListOrder.Down(AllShown, from));
    }

    [Fact]
    public void Down_Last_Nowhere()
    {
        Assert.Null(JobListOrder.Down(AllShown, 3));
    }

    [Fact]
    public void UpDown_HiddenJobsSkipped()
    {
        bool[] visible = [true, false, true, false, true];

        Assert.Equal(0, JobListOrder.Up(visible, 2));
        Assert.Equal(4, JobListOrder.Down(visible, 2));
    }

    [Fact]
    public void UpDown_OnlyHiddenJobsAround_Nowhere()
    {
        bool[] visible = [false, true, false];

        Assert.Null(JobListOrder.Up(visible, 1));
        Assert.Null(JobListOrder.Down(visible, 1));
    }

    // ------------------------------------------------------------------ Top / Bottom

    [Fact]
    public void Top_FirstIndex_NowhereIfAlreadyFirst()
    {
        Assert.Equal(0, JobListOrder.Top(2));
        Assert.Null(JobListOrder.Top(0));
    }

    [Fact]
    public void Bottom_LastIndex_NowhereIfAlreadyLast()
    {
        Assert.Equal(3, JobListOrder.Bottom(4, 1));
        Assert.Null(JobListOrder.Bottom(4, 3));
        Assert.Null(JobListOrder.Bottom(1, 0));
    }

    // ------------------------------------------------------------------ Drag and drop

    // Three items of 40 px: middles at 20, 60, 100
    private static readonly JobItemSpan?[] Spans = [new(0, 40), new(40, 40), new(80, 40)];

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(19, 0)]
    [InlineData(20, 1)]
    [InlineData(59, 1)]
    [InlineData(61, 2)]
    [InlineData(100, 3)]
    [InlineData(500, 3)]
    public void DropSlot_BeforeTheFirstItemWhoseMiddleIsBelow(double y, int expected)
    {
        Assert.Equal(expected, JobListOrder.DropSlot(Spans, y));
    }

    [Fact]
    public void DropSlot_HiddenItemsSkipped_AfterTheLastShown()
    {
        JobItemSpan?[] spans = [new(0, 40), null, new(40, 40), null];

        Assert.Equal(2, JobListOrder.DropSlot(spans, 30));
        Assert.Equal(3, JobListOrder.DropSlot(spans, 70));
    }

    [Fact]
    public void DropSlot_NothingShown_Zero()
    {
        Assert.Equal(0, JobListOrder.DropSlot([null, null], 10));
    }

    [Theory]
    [InlineData(0, 2, 1)]   // first, dropped between the 2nd and the 3rd
    [InlineData(0, 3, 2)]   // first, dropped at the end
    [InlineData(2, 0, 0)]   // last, dropped at the top
    [InlineData(2, 1, 1)]
    public void DropTarget_IndexOnceTakenOut(int from, int slot, int expected)
    {
        Assert.Equal(expected, JobListOrder.DropTarget(from, slot));
    }

    [Theory]
    [InlineData(1, 1)]      // just above itself
    [InlineData(1, 2)]      // just below itself
    public void DropTarget_OnItself_NoMove(int from, int slot)
    {
        Assert.Null(JobListOrder.DropTarget(from, slot));
    }

    [Fact]
    public void DropLineY_TopOfTheItem_OrBottomOfTheLastShown()
    {
        JobItemSpan?[] spans = [new(0, 40), new(40, 40), null];

        Assert.Equal(0, JobListOrder.DropLineY(spans, 0));
        Assert.Equal(40, JobListOrder.DropLineY(spans, 1));
        Assert.Equal(80, JobListOrder.DropLineY(spans, 2));
        Assert.Equal(80, JobListOrder.DropLineY(spans, 3));
    }

    [Fact]
    public void DropLineY_NothingShown_Null()
    {
        Assert.Null(JobListOrder.DropLineY([null], 1));
    }

    [Theory]
    [InlineData(100, 10, 90)]   // held where it was grabbed
    [InlineData(5, 10, 0)]      // above the list: stops at its top
    [InlineData(500, 10, 260)]  // below the list: stops at its bottom (300 - 40)
    public void GhostTop_UnderThePointer_InsideTheList(double y, double grabOffset, double expected)
    {
        Assert.Equal(expected, JobListOrder.GhostTop(y, grabOffset, ghostHeight: 40, listHeight: 300));
    }

    [Fact]
    public void GhostTop_ListShorterThanTheGhost_AtTheTop()
    {
        Assert.Equal(0, JobListOrder.GhostTop(30, 10, ghostHeight: 40, listHeight: 20));
    }

    [Fact]
    public void Span_MiddleAndBottom()
    {
        var span = new JobItemSpan(10, 30);

        Assert.Equal(25, span.Middle);
        Assert.Equal(40, span.Bottom);
    }
}
