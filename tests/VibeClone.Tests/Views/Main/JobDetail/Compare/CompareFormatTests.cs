using VibeClone.Tests.Localization;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

public class CompareFormatTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 15, 30, 0);

    // ------------------------------------------------------------------ Size

    [Theory]
    [InlineData(0, "0 o")]
    [InlineData(999, "999 o")]
    [InlineData(1_000, "1 Ko")]
    [InlineData(248_000, "248 Ko")]
    [InlineData(1_240_000, "1,2 Mo")]
    [InlineData(48_500_000, "48,5 Mo")]
    [InlineData(2_400_000_000, "2,4 Go")]
    public void Size_FrenchUnitsAndDecimalComma(long bytes, string expected)
    {
        Assert.Equal(expected, CompareFormat.Size(bytes));
    }

    // ------------------------------------------------------------------ Comparing

    [Theory]
    [InlineData(0, "")]
    [InlineData(999, "")]
    [InlineData(1_000, " (1 s)")]
    [InlineData(59_999, " (59 s)")]
    [InlineData(60_000, " (1 min 00 s)")]
    [InlineData(125_500, " (2 min 05 s)")]
    [InlineData(3_725_000, " (62 min 05 s)")]
    public void Comparing_ElapsedInWholeSeconds(int milliseconds, string elapsed)
    {
        Assert.Equal("Comparaison de la source et de la destination en cours…" + elapsed,
            CompareFormat.Comparing(TimeSpan.FromMilliseconds(milliseconds)));
    }

    // ------------------------------------------------------------------ Dates

    [Theory]
    [InlineData(0, "à l'instant")]
    [InlineData(59, "à l'instant")]
    [InlineData(60, "il y a 1 min")]
    [InlineData(59 * 60 + 59, "il y a 59 min")]
    [InlineData(3600, "il y a 1 h")]
    [InlineData(23 * 3600 + 3599, "il y a 23 h")]
    [InlineData(24 * 3600, "il y a 1 j")]
    [InlineData(6 * 86400 + 86399, "il y a 6 j")]
    public void ShortDate_RecentIsRelative(int secondsAgo, string expected)
    {
        Assert.Equal(expected, CompareFormat.ShortDate(Now.AddSeconds(-secondsAgo), Now));
    }

    [Fact]
    public void ShortDate_SevenDaysOrMore_ShortDate()
    {
        Assert.Equal("02/12/26 15:30", CompareFormat.ShortDate(Now.AddDays(-7), Now));
        Assert.Equal("03/01/24 08:05", CompareFormat.ShortDate(new DateTime(2024, 1, 3, 8, 5, 0), Now));
    }

    [Fact]
    public void ShortDate_InTheFuture_ShortDate()
    {
        Assert.Equal("09/12/26 15:40", CompareFormat.ShortDate(Now.AddMinutes(10), Now));
    }

    [Fact]
    public void FullDate_WithSeconds()
    {
        Assert.Equal("03/12/2026 21:55:12", CompareFormat.FullDate(new DateTime(2026, 12, 3, 21, 55, 12)));
    }

    [Fact]
    public void Dates_InEnglish_YearFirst()
    {
        using var _ = TestLanguage.Use("en");

        // "03/12" would be read as March 12 in the US, December 3 elsewhere.
        Assert.Equal("2024-01-03 08:05", CompareFormat.ShortDate(new DateTime(2024, 1, 3, 8, 5, 0), Now));
        Assert.Equal("2026-12-03 21:55:12", CompareFormat.FullDate(new DateTime(2026, 12, 3, 21, 55, 12)));
        Assert.Equal("2 d ago", CompareFormat.ShortDate(Now.AddDays(-2), Now));
    }

    [Theory]
    [InlineData("fr-CA")]
    [InlineData("en-US")]
    public void Dates_SeparatorsOfTheMachineIgnored(string culture)
    {
        // "Automatique" follows the system language: fr-CA writes dates with "-" by default.
        using var _ = TestLanguage.Use(culture);
        var expected = culture.StartsWith("fr") ? "03/01/24 08:05" : "2024-01-03 08:05";

        Assert.Equal(expected, CompareFormat.ShortDate(new DateTime(2024, 1, 3, 8, 5, 0), Now));
    }

    // ------------------------------------------------------------------ Full paths

    [Theory]
    [InlineData(@"C:\Users\alice\Documents", "Factures/2026/f.pdf", @"C:\Users\alice\Documents\Factures\2026\f.pdf")]
    [InlineData(@"C:\Users\alice\Documents\", "f.pdf", @"C:\Users\alice\Documents\f.pdf")]
    [InlineData(@"C:\", "Photos/a.jpg", @"C:\Photos\a.jpg")]
    [InlineData("C:", "a.jpg", @"C:\a.jpg")]
    [InlineData("D:/Backup", "a/b.txt", @"D:\Backup\a\b.txt")]
    [InlineData(@"\\nas\backup\Documents", "Notes/todo.txt", @"\\nas\backup\Documents\Notes\todo.txt")]
    public void FullPath_WindowsPaths_Backslashes(string root, string relative, string expected)
    {
        Assert.Equal(expected, CompareFormat.FullPath(root, relative));
    }

    [Theory]
    [InlineData("nas:backup/Documents", "Projets/notes.md", "nas:backup/Documents/Projets/notes.md")]
    [InlineData("nas:backup/Documents/", "notes.md", "nas:backup/Documents/notes.md")]
    [InlineData("nas:", "notes.md", "nas:notes.md")]
    [InlineData("gdrive:/Photos", "a.jpg", "gdrive:/Photos/a.jpg")]
    [InlineData("/home/alice", "a/b.txt", "/home/alice/a/b.txt")]
    public void FullPath_RemotesAndUnix_Slashes(string root, string relative, string expected)
    {
        Assert.Equal(expected, CompareFormat.FullPath(root, relative));
    }

    [Theory]
    [InlineData("", "Factures/f.pdf", "Factures/f.pdf")]
    [InlineData("  ", "f.pdf", "f.pdf")]
    [InlineData(@"  C:\Docs  ", "f.pdf", @"C:\Docs\f.pdf")]
    public void FullPath_EmptyOrPaddedRoot(string root, string relative, string expected)
    {
        Assert.Equal(expected, CompareFormat.FullPath(root, relative));
    }

    [Fact]
    public void ReadOnlyNote_FirstBisyncRunOrNot()
    {
        Assert.Equal(CompareFormat.BisyncNote, CompareFormat.ReadOnlyNote(hasBisyncListings: true));
        Assert.Equal(CompareFormat.BisyncFirstRunNote, CompareFormat.ReadOnlyNote(hasBisyncListings: false));
        Assert.Contains("--resync", CompareFormat.BisyncFirstRunNote);
        Assert.Contains(".conflict1", CompareFormat.BisyncNote);
    }
}
