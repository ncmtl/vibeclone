using VibeClone.Rclone;

namespace VibeClone.Rclone.Tests;

public class CompareItemTests
{
    [Theory]
    [InlineData(true, true, CompareState.Equal)]
    [InlineData(true, false, CompareState.LeftOnly)]
    [InlineData(false, true, CompareState.RightOnly)]
    public void Folder_StateFromItsSides_PathEndsWithSlash(bool onLeft, bool onRight, CompareState state)
    {
        var folder = CompareItem.Folder("photos/2020", onLeft, onRight);

        Assert.Equal(new CompareItem("photos/2020/", state), folder);
        Assert.True(folder.IsFolder);
        Assert.Equal((onLeft, onRight), (folder.OnLeft, folder.OnRight));
    }

    [Fact]
    public void Folder_FinalSlashGivenOrNot_SamePath()
    {
        Assert.Equal("a/", CompareItem.Folder("a/", true, true).Path);
    }

    [Theory]
    [InlineData(CompareState.LeftOnly, true, false)]
    [InlineData(CompareState.RightOnly, false, true)]
    [InlineData(CompareState.LeftNewer, true, true)]
    [InlineData(CompareState.Conflict, true, true)]
    public void File_SidesFromItsState(CompareState state, bool onLeft, bool onRight)
    {
        var file = new CompareItem("a.txt", state);

        Assert.False(file.IsFolder);
        Assert.Equal((onLeft, onRight), (file.OnLeft, file.OnRight));
    }
}
