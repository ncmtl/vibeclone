using System.Text.Json;

namespace VibeClone.Rclone.Cli.Tests;

public class RcloneListingTests
{
    // As rclone 1.76 writes it: one entry per line, between "[" and "]"
    private static readonly string[] LsJson =
    [
        "[",
        """{"Path":"a.txt","Name":"a.txt","Size":4,"MimeType":"text/plain; charset=utf-8","ModTime":"2026-12-12T11:15:39.7745210-05:00","IsDir":false,"Hashes":{"md5":"5c9597f3c8245907ea71a89d9d39d08e"}},""",
        """{"Path":"sub/é t.txt","Name":"é t.txt","Size":6,"MimeType":"text/plain; charset=utf-8","ModTime":"2026-12-12T11:15:39.7755212-05:00","IsDir":false}""",
        "]",
    ];

    [Fact]
    public void ParseLsJson_PathSizeDate()
    {
        var files = RcloneListing.ParseLsJson(LsJson);

        Assert.Equal(
            [
                new ListedFile("a.txt", 4, new DateTimeOffset(2026, 12, 12, 11, 15, 39, TimeSpan.FromHours(-5)).AddTicks(7745210)),
                new ListedFile("sub/é t.txt", 6, new DateTimeOffset(2026, 12, 12, 11, 15, 39, TimeSpan.FromHours(-5)).AddTicks(7755212)),
            ],
            files);
    }

    [Fact]
    public void ParseLsJson_HashAsked_ThatTypeOrNull()
    {
        var files = RcloneListing.ParseLsJson(LsJson, "md5");

        Assert.Equal("5c9597f3c8245907ea71a89d9d39d08e", files[0].Hash);
        Assert.Null(files[1].Hash);
    }

    [Fact]
    public void ParseLsJson_Empty()
    {
        Assert.Empty(RcloneListing.ParseLsJson(["[", "]"]));
    }

    [Fact]
    public void ParseLsJson_Folders_PathOnly_NoSizeOrDate()
    {
        var files = RcloneListing.ParseLsJson(["""[{"Path":"sub","Name":"sub","Size":-1,"ModTime":"2026-12-12T11:15:39Z","IsDir":true}]"""]);

        Assert.Equal([new ListedFile("sub", 0, default, IsDir: true)], files);
    }

    [Fact]
    public void ParseLsJson_NotJson_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => RcloneListing.ParseLsJson(["2026/12/12 11:15:40 ERROR : error listing: directory not found"]));
    }

    [Fact]
    public void ParseFeatures_PrecisionInNanoseconds_Hashes()
    {
        var features = RcloneListing.ParseFeatures(["{", "\"Name\": \"local\",", "\"Precision\": 100,", "\"Hashes\": [\"md5\", \"sha1\"]", "}"]);

        Assert.Equal(TimeSpan.FromTicks(1), features.Precision);
        Assert.Equal(["md5", "sha1"], features.Hashes);
    }

    [Fact]
    public void ParseFeatures_ModTimeNotSupported_NoPrecision()
    {
        // rclone's fs.ModTimeNotSupported: 100 years in nanoseconds
        var features = RcloneListing.ParseFeatures(["""{"Precision": 3153600000000000000, "Hashes": null}"""]);

        Assert.Null(features.Precision);
        Assert.Empty(features.Hashes);
    }

    [Theory]
    [InlineData(new[] { "sha1", "md5", "crc32" }, new[] { "crc32", "md5" }, "md5")]
    [InlineData(new[] { "sha1", "quickxor" }, new[] { "quickxor", "sha1" }, "sha1")]
    [InlineData(new[] { "whirlpool", "xxh3" }, new[] { "xxh3" }, "xxh3")]
    [InlineData(new[] { "md5" }, new[] { "sha1" }, null)]
    [InlineData(new string[0], new[] { "md5" }, null)]
    public void CommonHash_TheMostCommonOneBothKnow(string[] left, string[] right, string? expected)
    {
        Assert.Equal(expected, RcloneListing.CommonHash(new RcloneFeatures(null, left), new RcloneFeatures(null, right)));
    }

    [Fact]
    public void ModifyWindow_TheCoarserPrecision()
    {
        var local = new RcloneFeatures(TimeSpan.FromTicks(1), []);
        var fat = new RcloneFeatures(TimeSpan.FromSeconds(2), []);

        Assert.Equal(TimeSpan.FromSeconds(2), RcloneListing.ModifyWindow(local, fat));
        Assert.Equal(TimeSpan.FromSeconds(2), RcloneListing.ModifyWindow(fat, local));
    }

    [Fact]
    public void ModifyWindow_PreciseSides_OneSecondAtLeast()
    {
        // Two NTFS disks (100 ns): a copy that lost or gained the fraction of a second is still the same file
        var ntfs = new RcloneFeatures(TimeSpan.FromTicks(1), []);

        Assert.Equal(TimeSpan.FromSeconds(1), RcloneListing.ModifyWindow(ntfs, ntfs));
    }

    [Fact]
    public void ModifyWindow_OneSideWithoutDates_None()
    {
        Assert.Null(RcloneListing.ModifyWindow(new RcloneFeatures(TimeSpan.FromTicks(1), []), new RcloneFeatures(null, [])));
    }
}
