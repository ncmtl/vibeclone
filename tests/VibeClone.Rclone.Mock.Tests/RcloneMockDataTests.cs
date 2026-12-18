using VibeClone.Rclone;

namespace VibeClone.Rclone.Mock.Tests;

public class RcloneMockDataTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 15, 0, 0);

    [Fact]
    public void ForPreview_SmallSetFirst_ThenTheEmptyFolders_ThenTheVideos_ThenAboutAThousandPhotos()
    {
        var items = RcloneMockData.ForPreview(Now);
        var small = RcloneMockData.Small(Now);
        var empty = RcloneMockData.EmptyFolders();
        var videos = RcloneMockData.Videos(Now);

        Assert.Equal(small, items.Take(small.Count));
        Assert.Equal(empty, items.Skip(small.Count).Take(empty.Count));
        Assert.Equal(videos, items.Skip(small.Count + empty.Count).Take(videos.Count));
        var photos = items.Skip(small.Count + empty.Count + videos.Count).ToList();
        Assert.Equal(RcloneMockData.PhotoFolders * RcloneMockData.PhotosPerFolder, photos.Count);
        Assert.All(photos, i => Assert.StartsWith("Photos/Vacances ", i.Path));
    }

    [Fact]
    public void Videos_NewInTheSource_LargeEnoughForASlowTransfer()
    {
        var videos = RcloneMockData.Videos(Now);

        Assert.NotEmpty(videos);
        Assert.All(videos, v =>
        {
            Assert.Equal(CompareState.LeftOnly, v.State);
            Assert.StartsWith("Vidéos/", v.Path);
            // A tick sends at most 2,5 % of the whole run: a video takes several ticks
            Assert.True(v.LeftSize > RcloneMockData.ForPreview(Now).Sum(i => i.LeftSize ?? 0) / 40);
        });
    }

    [Fact]
    public void Small_EveryState_PathsWithSlashes()
    {
        var items = RcloneMockData.Small(Now);

        Assert.Equal(Enum.GetValues<CompareState>().Order(), items.Select(i => i.State).Distinct().Order());
        Assert.Contains(items, i => i.Path == "Projets/VibeClone/notes.md" && i.State == CompareState.LeftNewer);
        Assert.Equal(items.Count, items.Select(i => i.Path).Distinct().Count());
    }

    [Theory]
    [InlineData(CompareState.Equal, true, true)]
    [InlineData(CompareState.LeftOnly, true, false)]
    [InlineData(CompareState.RightOnly, false, true)]
    [InlineData(CompareState.LeftNewer, true, true)]
    [InlineData(CompareState.RightNewer, true, true)]
    [InlineData(CompareState.Conflict, true, true)]
    public void Small_SizesAndDatesOnTheSidesWhereTheFileIs(CompareState state, bool left, bool right)
    {
        Assert.All(RcloneMockData.Small(Now).Where(i => i.State == state), i =>
        {
            Assert.Equal(left, i.LeftSize.HasValue && i.LeftDate.HasValue);
            Assert.Equal(right, i.RightSize.HasValue && i.RightDate.HasValue);
        });
    }

    [Fact]
    public void Small_NewerSideHasTheMoreRecentDate()
    {
        var items = RcloneMockData.Small(Now);

        Assert.All(items.Where(i => i.State == CompareState.LeftNewer), i => Assert.True(i.LeftDate > i.RightDate));
        Assert.All(items.Where(i => i.State == CompareState.RightNewer), i => Assert.True(i.RightDate > i.LeftDate));
    }

    [Fact]
    public void Photos_OneFolderPerYear_UpToThisYear()
    {
        var photos = RcloneMockData.Photos(Now, folders: 3, photosPerFolder: 20).ToList();

        Assert.Equal(["Photos/Vacances 2024", "Photos/Vacances 2025", "Photos/Vacances 2026"],
            photos.Select(p => p.Path[..p.Path.LastIndexOf('/')]).Distinct());
        Assert.Equal(60, photos.Count);
        Assert.Equal("Photos/Vacances 2024/IMG_0001.jpg", photos[0].Path);
    }

    [Fact]
    public void Photos_EveryStateRepresented_OneConflictPerFolder()
    {
        var states = RcloneMockData.Photos(Now, folders: 2, photosPerFolder: 110).GroupBy(p => p.State).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(Enum.GetValues<CompareState>().Order(), states.Keys.Order());
        Assert.Equal(2, states[CompareState.Conflict]);
        Assert.Equal(22, states[CompareState.Equal]);
    }

    [Fact]
    public void Photos_SameOnEveryCall()
    {
        Assert.Equal(RcloneMockData.Photos(Now, 2, 50), RcloneMockData.Photos(Now, 2, 50));
    }

    [Fact]
    public void Photos_SizesBetween2And6MB_DatesInThePast()
    {
        var photos = RcloneMockData.Photos(Now, 3, 110).ToList();

        Assert.All(photos, p => Assert.InRange(p.LeftSize ?? p.RightSize!.Value, 1_800_000, 6_100_000));
        Assert.All(photos, p => Assert.True((p.LeftDate ?? p.RightDate!.Value) < Now));
    }
}
