using VibeClone.Rclone;

namespace VibeClone.Rclone.Cli.Tests;

public class RcloneCommandLineTests
{
    private static SyncRequest Job(SyncMode mode = SyncMode.Copy) => new()
    {
        Source = @"C:\Docs",
        Destination = "nas:docs",
        Mode = mode,
    };

    [Theory]
    [InlineData(SyncMode.Copy, "copy")]
    [InlineData(SyncMode.Sync, "sync")]
    [InlineData(SyncMode.Bisync, "bisync")]
    public void BuildArguments_StartsWithTheModesSubcommand(SyncMode mode, string command)
    {
        Assert.Equal(command, RcloneCommandLine.BuildArguments(Job(mode))[0]);
    }

    [Theory]
    [InlineData(SyncMode.Sync, true)]
    [InlineData(SyncMode.Copy, false)]
    [InlineData(SyncMode.Bisync, false)]
    public void BuildArguments_Mirror_DeletesDuringTheRun(SyncMode mode, bool expected)
    {
        Assert.Equal(expected, RcloneCommandLine.BuildArguments(Job(mode)).Contains("--delete-during"));
    }

    [Theory]
    [InlineData(SyncMode.Bisync, true)]
    [InlineData(SyncMode.Sync, false)]
    [InlineData(SyncMode.Copy, false)]
    public void BuildArguments_TwoWay_RecoversFromAnInterruptedRun(SyncMode mode, bool expected)
    {
        var args = RcloneCommandLine.BuildArguments(Job(mode));

        Assert.Equal(expected, args.Contains("--recover"));
        Assert.Equal(expected, args.Contains("--resilient"));
    }

    [Fact]
    public void BuildArguments_Bisync_EmptyFoldersWorkDirNoColors()
    {
        var args = RcloneCommandLine.BuildArguments(Job(SyncMode.Bisync) with { BisyncWorkDir = "travail" });

        Assert.Contains("--create-empty-src-dirs", args);
        Assert.Equal("travail", args[args.IndexOf("--workdir") + 1]);
        Assert.Equal("NEVER", args[args.IndexOf("--color") + 1]);
        Assert.DoesNotContain("--resync", args);
    }

    [Fact]
    public void BuildArguments_BisyncResync_TheNewerWins()
    {
        var args = RcloneCommandLine.BuildArguments(Job(SyncMode.Bisync), resync: true);

        Assert.Contains("--resync", args);
        Assert.Equal("newer", args[args.IndexOf("--resync-mode") + 1]);
        Assert.DoesNotContain("--workdir", args);
    }

    [Theory]
    [InlineData(SyncMode.Sync)]
    [InlineData(SyncMode.Copy)]
    public void BuildArguments_OtherModes_NoBisyncArguments(SyncMode mode)
    {
        var args = RcloneCommandLine.BuildArguments(Job(mode) with { BisyncWorkDir = "travail" }, resync: true);

        Assert.DoesNotContain("--workdir", args);
        Assert.DoesNotContain("--resync", args);
    }

    [Fact]
    public void BuildArguments_OneArgumentPerItem_Unquoted()
    {
        var job = new SyncRequest
        {
            Source = @"C:\Mes documents",
            Destination = "nas:mes docs",
            Deletion = DeletionMode.MoveToBackupDir,
            BackupDir = "nas:mes versions",
            Exclude = ["/Mes fichiers/**"],
        };

        var args = RcloneCommandLine.BuildArguments(job);

        Assert.Equal(
            ["copy", @"C:\Mes documents", "nas:mes docs", "-v", "--use-json-log", "--stats", "1s", "--modify-window", "1s", "--backup-dir", "nas:mes versions",
             "--transfers", "1", "--filter", "- /Mes fichiers/**"],
            args);
    }

    [Fact]
    public void Format_Defaults()
    {
        Assert.Equal(@"rclone copy C:\Docs nas:docs -v --use-json-log --stats 1s --modify-window 1s --transfers 1", RcloneCommandLine.Format(Job()));
    }

    [Fact]
    public void Format_QuotesArgumentsWithSpaces()
    {
        var job = new SyncRequest { Source = @"C:\Mes documents", Destination = "nas:mes docs" };

        Assert.Equal(@"rclone copy ""C:\Mes documents"" ""nas:mes docs"" -v --use-json-log --stats 1s --modify-window 1s --transfers 1", RcloneCommandLine.Format(job));
    }

    [Theory]
    [InlineData(CompareMode.SizeAndDate, "--modify-window")]
    [InlineData(CompareMode.Checksum, "--checksum")]
    [InlineData(CompareMode.SizeOnly, "--size-only")]
    public void BuildArguments_CompareMode(CompareMode mode, string expectedFlag)
    {
        var job = Job() with { Compare = mode };

        var args = RcloneCommandLine.BuildArguments(job);

        var compareFlags = args.Where(a => a is "--checksum" or "--size-only" or "--modify-window").ToList();
        Assert.Equal([expectedFlag], compareFlags);
    }

    [Theory]
    [InlineData(SyncMode.Copy)]
    [InlineData(SyncMode.Sync)]
    [InlineData(SyncMode.Bisync)]
    public void BuildArguments_SizeAndDate_DatesOneSecondApartAreTheSame(SyncMode mode)
    {
        var args = RcloneCommandLine.BuildArguments(Job(mode));

        Assert.Equal("1s", args[args.IndexOf("--modify-window") + 1]);
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight)]
    [InlineData(SyncAction.CopyToLeft)]
    public void PlanArguments_CopySizeAndDate_DatesOneSecondApartAreTheSame(SyncAction action)
    {
        var line = RcloneCommandLine.Format(RcloneCommandLine.PlanArguments(Job(), action, "liste.txt"));

        Assert.Contains("--modify-window 1s", line);
    }

    [Theory]
    [InlineData(CompareMode.Checksum)]
    [InlineData(CompareMode.SizeOnly)]
    public void PlanArguments_CopyWithoutDates_NoDateTolerance(CompareMode mode)
    {
        var args = RcloneCommandLine.PlanArguments(Job() with { Compare = mode }, SyncAction.CopyToRight, "liste.txt");

        Assert.DoesNotContain("--modify-window", args);
    }

    [Fact]
    public void BuildArguments_BackupDir_OnlyWhenEnabledAndSet()
    {
        var job = Job(SyncMode.Sync) with { BackupDir = "nas:_versions" };
        Assert.DoesNotContain("--backup-dir", RcloneCommandLine.BuildArguments(job));   // "delete" option

        job = job with { Deletion = DeletionMode.MoveToBackupDir };
        Assert.Contains("--backup-dir nas:_versions", RcloneCommandLine.Format(job));

        job = job with { BackupDir = "" };
        Assert.DoesNotContain("--backup-dir", RcloneCommandLine.BuildArguments(job));   // enabled but empty
    }

    [Fact]
    public void BuildArguments_TransfersAndBandwidthLimit()
    {
        var job = Job() with { Transfers = 8, BwLimit = "20M" };

        var line = RcloneCommandLine.Format(job);

        Assert.Contains("--transfers 8", line);
        Assert.Contains("--bwlimit 20M", line);
    }

    [Fact]
    public void FilterArguments_NoRule_Nothing()
    {
        Assert.Empty(RcloneCommandLine.FilterArguments(Job()));
    }

    [Fact]
    public void FilterArguments_ExclusionsFirst_ThenInclusions_ThenTheRest_IgnoresBlankRules()
    {
        var job = Job() with { Include = ["*.jpg", " ", " *.heic "], Exclude = ["/Mes fichiers/**", "", "*.tmp"] };

        Assert.Equal(
            ["--filter", "- /Mes fichiers/**", "--filter", "- *.tmp", "--filter", "+ *.jpg", "--filter", "+ *.heic", "--filter", "- **"],
            RcloneCommandLine.FilterArguments(job));
    }

    [Fact]
    public void FilterArguments_OnlyExclusions_EverythingElseKept()
    {
        var job = Job() with { Exclude = ["*.tmp"] };

        Assert.Equal(["--filter", "- *.tmp"], RcloneCommandLine.FilterArguments(job));
    }

    [Fact]
    public void FilterArguments_IncludeEverything_ExclusionsStillApply()
    {
        var job = Job() with { Include = ["**"], Exclude = ["*.tmp"] };

        Assert.Equal(["--filter", "- *.tmp", "--filter", "+ **", "--filter", "- **"], RcloneCommandLine.FilterArguments(job));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void FilterArguments_ExcludeAlsoBoxes_EachItsRules(bool system, bool temp, bool dev)
    {
        var job = Job() with { ExcludeSystem = system, ExcludeTemp = temp, ExcludeDev = dev };
        var rules = system ? RcloneCommandLine.SystemRules : temp ? RcloneCommandLine.TempRules : RcloneCommandLine.DevRules;

        Assert.Equal(rules.SelectMany(r => new[] { "--filter", "- " + r }), RcloneCommandLine.FilterArguments(job));
    }

    [Fact]
    public void FilterArguments_ExcludeAlsoBoxes_BeforeTheJobsOwnRules()
    {
        var job = Job() with { ExcludeSystem = true, ExcludeTemp = true, ExcludeDev = true, Exclude = ["*.bak"], Include = ["*.jpg"] };

        var rules = RcloneCommandLine.FilterArguments(job).Where((_, i) => i % 2 == 1).ToList();

        Assert.Equal(
            [.. RcloneCommandLine.SystemRules.Select(r => "- " + r), .. RcloneCommandLine.TempRules.Select(r => "- " + r),
             .. RcloneCommandLine.DevRules.Select(r => "- " + r), "- *.bak", "+ *.jpg", "- **"],
            rules);
    }

    [Fact]
    public void ExcludeAlsoRules_WhatTheBoxesSay()
    {
        Assert.Contains("[Tt]humbs.db", RcloneCommandLine.SystemRules);
        Assert.Contains("[Dd]esktop.ini", RcloneCommandLine.SystemRules);
        Assert.Contains(".DS_Store", RcloneCommandLine.SystemRules);
        Assert.Contains("*.tmp", RcloneCommandLine.TempRules);
        Assert.Contains("~$*", RcloneCommandLine.TempRules);
        Assert.Equal(["node_modules/**", "bin/**", "obj/**", ".git/**"], RcloneCommandLine.DevRules);
    }

    [Fact]
    public void BuildArguments_Filters_AtTheEnd()
    {
        var job = Job() with { Include = ["*.jpg"], Exclude = ["/Mes fichiers/**"] };

        var line = RcloneCommandLine.Format(job);

        Assert.EndsWith(@"--filter ""- /Mes fichiers/**"" --filter ""+ *.jpg"" --filter ""- **""", line);
    }

    // ------------------------------------------------------------------ Comparison and plans

    [Fact]
    public void FeaturesArguments()
    {
        Assert.Equal(["backend", "features", "nas:docs"], RcloneCommandLine.FeaturesArguments("nas:docs"));
    }

    [Fact]
    public void ListArguments_FilesAndFoldersBelowThePath_WithTheJobsFilters()
    {
        var job = Job() with { Include = ["*.jpg"], Exclude = ["*.tmp"] };

        Assert.Equal(["lsjson", "nas:docs", "-R", "--filter", "- *.tmp", "--filter", "+ *.jpg", "--filter", "- **"],
            RcloneCommandLine.ListArguments(job, "nas:docs", null));
    }

    [Fact]
    public void ListArguments_WithAHash_OnlyThatType()
    {
        Assert.EndsWith(@"--hash --hash-type md5", RcloneCommandLine.Format(RcloneCommandLine.ListArguments(Job(), @"C:\Docs", "md5")));
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight, "copy", @"C:\Docs", "nas:docs")]
    [InlineData(SyncAction.CopyToLeft, "copy", "nas:docs", @"C:\Docs")]
    [InlineData(SyncAction.DeleteRight, "delete", "nas:docs", null)]
    [InlineData(SyncAction.DeleteLeft, "delete", @"C:\Docs", null)]
    public void PlanArguments_TheCommandOfEachAction_OnTheListedFiles(SyncAction action, string command, string first, string? second)
    {
        var args = RcloneCommandLine.PlanArguments(Job(), action, "liste.txt");

        Assert.Equal(second is null ? [command, first] : [command, first, second], args.Take(second is null ? 2 : 3));
        Assert.Equal(["--files-from-raw", "liste.txt", "-v", "--use-json-log", "--stats", "1s"], args.Skip(second is null ? 2 : 3).Take(6));
    }

    [Fact]
    public void PlanArguments_Copy_CompareTransfersBandwidth_NoFilters()
    {
        var job = Job() with { Compare = CompareMode.Checksum, Transfers = 8, BwLimit = "20M", Include = ["*.jpg"] };

        var line = RcloneCommandLine.Format(RcloneCommandLine.PlanArguments(job, SyncAction.CopyToRight, "liste.txt"));

        Assert.EndsWith("--files-from-raw liste.txt -v --use-json-log --stats 1s --checksum --transfers 8 --bwlimit 20M", line);
    }

    [Fact]
    public void PlanArguments_Delete_NothingElse()
    {
        var job = Job() with { Transfers = 8, BwLimit = "20M" };

        Assert.Equal(["delete", "nas:docs", "--files-from-raw", "liste.txt", "-v", "--use-json-log", "--stats", "1s"],
            RcloneCommandLine.PlanArguments(job, SyncAction.DeleteRight, "liste.txt"));
    }

    [Fact]
    public void PlanArguments_BackupFolder_DeletedMovedThere_ReplacedKeptThere()
    {
        var job = Job() with { Deletion = DeletionMode.MoveToBackupDir, BackupDir = "nas:_versions" };

        Assert.Equal(["move", "nas:docs", "nas:_versions", "--files-from-raw", "liste.txt", "-v", "--use-json-log", "--stats", "1s"],
            RcloneCommandLine.PlanArguments(job, SyncAction.DeleteRight, "liste.txt"));
        Assert.Contains("--backup-dir nas:_versions", RcloneCommandLine.Format(RcloneCommandLine.PlanArguments(job, SyncAction.CopyToRight, "l")));
        // The backup folder is on the destination side
        Assert.DoesNotContain("--backup-dir", RcloneCommandLine.PlanArguments(job, SyncAction.CopyToLeft, "l"));
    }

    [Theory]
    [InlineData(SyncAction.None)]
    [InlineData(SyncAction.Skip)]
    public void PlanArguments_NothingToRun_Throws(SyncAction action)
    {
        Assert.Throws<ArgumentException>(() => RcloneCommandLine.PlanArguments(Job(), action, "liste.txt"));
    }

    [Fact]
    public void RmdirsArguments_OnTheSideOfTheDeletions_RootLeft_FilterRules()
    {
        Assert.Equal(["rmdirs", "nas:docs", "--leave-root", "--filter-from", "regles.txt", "-v", "--use-json-log", "--stats", "1s"],
            RcloneCommandLine.RmdirsArguments(Job(), SyncAction.DeleteRight, "regles.txt"));
        Assert.Equal(Job().Source, RcloneCommandLine.RmdirsArguments(Job(), SyncAction.DeleteLeft, "regles.txt")[1]);
    }

    [Theory]
    [InlineData(SyncAction.CopyToRight)]
    [InlineData(SyncAction.None)]
    public void RmdirsArguments_NotADeletion_Throws(SyncAction side)
    {
        Assert.Throws<ArgumentException>(() => RcloneCommandLine.RmdirsArguments(Job(), side, "regles.txt"));
    }

    [Fact]
    public void FolderFilterRules_EachFolderWithItsContent_ThenTheRestExcluded_PatternCharactersEscaped()
    {
        Assert.Equal(["+ /ok/**", "+ /Photos 2020/été/**", @"+ /x\[1\]/y\{2\}/**", @"+ /a\*b\?c\\d/**", "- **"],
            RcloneCommandLine.FolderFilterRules(["ok/", "Photos 2020/été", "x[1]/y{2}/", @"a*b?c\d"]));
    }

    [Fact]
    public void MkdirArguments_CopyFromTheOtherSide_EmptyFolders_FilterRules()
    {
        Assert.Equal(["copy", Job().Source, "nas:docs", "--create-empty-src-dirs", "--filter-from", "regles.txt", "-v", "--use-json-log", "--stats", "1s"],
            RcloneCommandLine.MkdirArguments(Job(), SyncAction.CopyToRight, "regles.txt"));
        Assert.Equal(["copy", "nas:docs", Job().Source], RcloneCommandLine.MkdirArguments(Job(), SyncAction.CopyToLeft, "regles.txt")[..3]);
    }

    [Theory]
    [InlineData(SyncAction.DeleteRight)]
    [InlineData(SyncAction.Skip)]
    public void MkdirArguments_NotACopy_Throws(SyncAction side)
    {
        Assert.Throws<ArgumentException>(() => RcloneCommandLine.MkdirArguments(Job(), side, "regles.txt"));
    }

    [Fact]
    public void FolderCreateRules_EachFolderAndItsParents_FoldersOnly_OnceEach_Escaped()
    {
        Assert.Equal(["+ /Photos/", "+ /Photos/2020/", "+ /Photos/2021/", @"+ /x\[1\]/", "- **"],
            RcloneCommandLine.FolderCreateRules(["Photos/2020/", "Photos/2021", "x[1]/"]));
    }

    [Theory]
    [InlineData(new string[0], true)]
    [InlineData(new[] { "**" }, true)]
    [InlineData(new[] { " ** ", "" }, true)]
    [InlineData(new[] { "*.jpg" }, false)]
    [InlineData(new[] { "**", "*.jpg" }, false)]
    public void ListsFolders_OnlyWithoutInclusions(string[] include, bool expected)
    {
        Assert.Equal(expected, RcloneCommandLine.ListsFolders(Job() with { Include = include }));
    }
}
