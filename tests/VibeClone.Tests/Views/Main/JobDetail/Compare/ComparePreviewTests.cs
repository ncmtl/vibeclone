using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main.JobDetail.Compare;

/// <summary>ComparePreview: a job's preview kept apart from the screen (actions, files done, the run that followed it).</summary>
public sealed class ComparePreviewTests
{
    private static readonly JobDefinition Job = new() { Source = @"C:\Photos", Destination = "nas:photos", Mode = SyncMode.Sync };
    private static readonly IReadOnlyList<CompareItem> Items = RcloneMockData.Small(DateTime.Now);
    private static readonly FileTransfer Maquette = new("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);

    private static List<FileTransfer> ByPath(IEnumerable<FileTransfer> plan) => plan.OrderBy(t => t.Path, StringComparer.Ordinal).ToList();

    [Fact]
    public void New_DefaultActionsOfTheMode_JobsPaths()
    {
        var preview = new ComparePreview(Job, Items);

        Assert.All(preview.Files(), f => Assert.Equal(SyncActions.Default(f.State, SyncMode.Sync), f.Action));
        Assert.All(preview.Files(), f => Assert.Equal(f.Action, f.DefaultAction));
        Assert.Equal((@"C:\Photos", "nas:photos", SyncMode.Sync), (preview.Source, preview.Destination, preview.Mode));
        Assert.False(preview.Ran);
    }

    [Fact]
    public void Plan_DefaultActions_SameAsRclonesOwnPlan()
    {
        var preview = new ComparePreview(Job, Items);

        Assert.Equal(ByPath(SyncActions.Plan(Items, SyncMode.Sync)), ByPath(preview.Plan()!));
    }

    [Fact]
    public void Plan_FilesDone_Left()
    {
        var preview = new ComparePreview(Job, Items);

        Assert.True(preview.Tracker.MarkDone([Maquette]));

        Assert.Equal(ByPath(SyncActions.Plan(Items, SyncMode.Sync).Except([Maquette])), ByPath(preview.Plan()!));
    }

    [Fact]
    public void CanResume_NothingDone_False()
    {
        var preview = new ComparePreview(Job, Items);

        preview.EndRun(completed: false);

        Assert.False(preview.CanResume);
        Assert.NotNull(preview.Plan());
    }

    [Fact]
    public void CanResume_StoppedWithFilesDoneAndLeft_True_PlanTheFilesLeft()
    {
        var preview = new ComparePreview(Job, Items);
        preview.Tracker.MarkDone([Maquette]);

        preview.EndRun(completed: false);

        Assert.True(preview.CanResume);
        Assert.DoesNotContain(Maquette, preview.Plan()!);
    }

    [Fact]
    public void CanResume_EverythingDone_False()
    {
        var preview = new ComparePreview(Job, Items);
        preview.Tracker.MarkDone(SyncActions.Plan(Items, SyncMode.Sync));

        Assert.False(preview.CanResume);
        // No file left: only the folders the deletions emptied, in case the run stopped before removing them
        Assert.All(preview.Plan()!, t => Assert.True(t.IsFolder));
    }

    [Fact]
    public void EndRun_Completed_NoPlan_NoResume()
    {
        var preview = new ComparePreview(Job, Items);
        preview.Tracker.MarkDone([Maquette]);

        preview.EndRun(completed: true);

        Assert.True(preview.Ran);
        Assert.Null(preview.Plan());
        Assert.False(preview.CanResume);
    }

    [Fact]
    public void New_EmptyComparison_EmptyPlan()
    {
        var preview = new ComparePreview(Job, Array.Empty<CompareItem>());

        Assert.Empty(preview.Roots);
        Assert.Empty(preview.Plan()!);
        Assert.False(preview.CanResume);
    }

    // ------------------------------------------------------------------ Emptied folders

    private static readonly DateTime Date = new(2026, 12, 1);

    /// <summary>"ok/" only in the destination (deleted by a mirror), "photos/" kept by its file in both.</summary>
    private static readonly CompareItem[] WithAnEmptiedFolder =
    [
        new("ok/film.mp4", CompareState.RightOnly, RightSize: 10, RightDate: Date),
        new("ok/sous/note.txt", CompareState.RightOnly, RightSize: 5, RightDate: Date),
        new("photos/a.jpg", CompareState.Equal, 1, Date, 1, Date),
        new("photos/b.jpg", CompareState.RightOnly, RightSize: 1, RightDate: Date),
    ];

    [Fact]
    public void Plan_FilesThenTheFoldersTheDeletionsEmpty()
    {
        var preview = new ComparePreview(Job, WithAnEmptiedFolder);

        var plan = preview.Plan()!;

        Assert.Equal(FileTransfer.Folder("ok", SyncAction.DeleteRight), plan[^1]);
        Assert.Single(plan, t => t.IsFolder);
        Assert.Equal(3, plan.Count(t => !t.IsFolder));
    }

    [Fact]
    public void Plan_ActionChangedInThePreview_FolderKeptByItsFile_OnlyItsEmptiedSubfolder()
    {
        var preview = new ComparePreview(Job, WithAnEmptiedFolder);
        preview.Files().Single(f => f.RelativePath == "ok/film.mp4").Action = SyncAction.Skip;

        // "ok/" keeps film.mp4; "ok/sous/" is still emptied
        Assert.Equal([FileTransfer.Folder("ok/sous", SyncAction.DeleteRight)], preview.Plan()!.Where(t => t.IsFolder));
    }

    [Fact]
    public void Plan_AfterAStoppedRun_FilesDeletedByIt_FolderStillInThePlan()
    {
        var preview = new ComparePreview(Job, WithAnEmptiedFolder);
        preview.Tracker.MarkDone([new("ok/film.mp4", SyncAction.DeleteRight)]);

        var plan = preview.Plan()!;

        Assert.DoesNotContain(new FileTransfer("ok/film.mp4", SyncAction.DeleteRight), plan);
        Assert.Contains(FileTransfer.Folder("ok", SyncAction.DeleteRight), plan);
    }

    [Fact]
    public void Plan_SameAsTheDefaultPlanOfTheComparison()
    {
        var preview = new ComparePreview(Job, WithAnEmptiedFolder);

        Assert.Equal(ByPath(SyncActions.Plan(WithAnEmptiedFolder, SyncMode.Sync)), ByPath(preview.Plan()!));
    }

    // ------------------------------------------------------------------ Empty folders

    /// <summary>"vide/" only in the source, "ancien/" holding "ancien/vide/" only in the destination.</summary>
    private static readonly CompareItem[] WithEmptyFolders =
    [
        CompareItem.Folder("ancien", onLeft: false, onRight: true),
        CompareItem.Folder("ancien/vide", onLeft: false, onRight: true),
        CompareItem.Folder("vide", onLeft: true, onRight: false),
    ];

    [Fact]
    public void Plan_EmptyFolders_CreatedAndRemoved_TheEmptiedParentToo()
    {
        var preview = new ComparePreview(Job, WithEmptyFolders);

        Assert.Equal([FileTransfer.Folder("ancien/vide", SyncAction.DeleteRight), FileTransfer.Folder("vide", SyncAction.CopyToRight),
            FileTransfer.Folder("ancien", SyncAction.DeleteRight)], preview.Plan());
        Assert.Equal(ByPath(SyncActions.Plan(WithEmptyFolders, SyncMode.Sync)), ByPath(preview.Plan()!));
    }

    [Fact]
    public void Plan_EmptyFolderSkipped_NeitherItNorItsParent()
    {
        var preview = new ComparePreview(Job, WithEmptyFolders);
        preview.Files().Single(f => f.RelativePath == "ancien/vide").Action = SyncAction.Skip;

        Assert.Equal([FileTransfer.Folder("vide", SyncAction.CopyToRight)], preview.Plan());
    }

    [Fact]
    public void Plan_EmptyFolderDone_NoLongerInThePlan()
    {
        var preview = new ComparePreview(Job, WithEmptyFolders);
        preview.Tracker.MarkDone([FileTransfer.Folder("vide", SyncAction.CopyToRight)]);

        Assert.DoesNotContain(FileTransfer.Folder("vide", SyncAction.CopyToRight), preview.Plan()!);
    }

    // ------------------------------------------------------------------ Bidirectional

    [Fact]
    public void New_Bisync_DefaultActionsFromWhatChanged()
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Bisync };
        var preview = new ComparePreview(job, [
            new CompareItem("supprimé-r.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date) { Changed = ChangedSides.Right },
            new CompareItem("nouveau-r.txt", CompareState.RightOnly, RightSize: 1, RightDate: Date) { Changed = ChangedSides.Right },
        ]);

        Assert.Equal([SyncAction.DeleteLeft, SyncAction.CopyToLeft], preview.Files().Select(f => f.DefaultAction));
    }

    [Theory]
    [InlineData(SyncMode.Bisync, true)]
    [InlineData(SyncMode.Sync, false)]
    [InlineData(SyncMode.Copy, false)]
    public void IsReadOnly_Bisync_NoPlanNoResume_RcloneBisyncDecides(SyncMode mode, bool readOnly)
    {
        var preview = new ComparePreview(new JobDefinition { Source = "a", Destination = "b", Mode = mode }, Items);
        preview.Tracker.MarkDone([Maquette]);
        preview.EndRun(completed: false);

        Assert.Equal(readOnly, preview.IsReadOnly);
        Assert.Equal(readOnly, preview.Plan() is null);
        Assert.Equal(!readOnly, preview.CanResume);
    }

    [Fact]
    public void HasBisyncListings_WhatChangedKnown_True()
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Bisync };

        Assert.True(new ComparePreview(job, [new CompareItem("f.txt", CompareState.Equal) { Changed = ChangedSides.None }]).HasBisyncListings);
        Assert.False(new ComparePreview(job, [new CompareItem("f.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date)]).HasBisyncListings);
        Assert.False(new ComparePreview(job, Array.Empty<CompareItem>()).HasBisyncListings);
    }

    [Fact]
    public void HasBisyncListings_OtherModes_False()
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Sync };

        Assert.False(new ComparePreview(job, [new CompareItem("f.txt", CompareState.Equal) { Changed = ChangedSides.None }]).HasBisyncListings);
    }

    [Fact]
    public void BisyncChanges_WhatThePreviewShows_NotYetDone_OnceOnly()
    {
        var job = new JobDefinition { Source = "a", Destination = "b", Mode = SyncMode.Bisync };
        var preview = new ComparePreview(job, [
            new CompareItem("nouveau.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date) { Changed = ChangedSides.Left },
            new CompareItem("supprimé.txt", CompareState.RightOnly, RightSize: 1, RightDate: Date) { Changed = ChangedSides.Left },
            new CompareItem("conflit.txt", CompareState.Conflict, 1, Date, 2, Date) { Changed = ChangedSides.Both },
            new CompareItem("pareil.txt", CompareState.Equal, 1, Date, 1, Date) { Changed = ChangedSides.None },
            new CompareItem("vide/", CompareState.LeftOnly, LeftDate: Date) { Changed = ChangedSides.Left },
            new CompareItem("fait.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date) { Changed = ChangedSides.Left },
        ]);
        preview.Tracker.MarkDone([new FileTransfer("fait.txt", SyncAction.CopyToRight)]);

        Assert.Equal(
            [new FileTransfer("nouveau.txt", SyncAction.CopyToRight), new FileTransfer("supprimé.txt", SyncAction.DeleteRight), new FileTransfer("vide/", SyncAction.CopyToRight)],
            preview.BisyncChanges().OrderBy(t => t.Path, StringComparer.Ordinal));

        preview.EndRun(completed: true);
        Assert.Empty(preview.BisyncChanges());
    }

    [Fact]
    public void BisyncChanges_OtherModes_Empty()
    {
        Assert.Empty(new ComparePreview(Job, Items).BisyncChanges());
    }

    // ------------------------------------------------------------------ Exclude

    private static List<string> Paths(ComparePreview preview) =>
        [.. preview.Roots.SelectMany(All).Select(e => e.PlanPath)];

    private static IEnumerable<CompareEntry> All(CompareEntry entry) => entry.Children.SelectMany(All).Prepend(entry);

    [Fact]
    public void Exclude_Extension_DropsThoseFilesEverywhere_KeepsTheOthersAndTheirActions()
    {
        var preview = new ComparePreview(Job, Items);
        var notes = preview.Files().Single(f => f.Name == "notes.md");
        notes.Action = SyncAction.Skip;

        Assert.True(preview.Exclude(new ExcludePattern(ExcludeKind.Extension, "pdf")));

        Assert.DoesNotContain(preview.Files(), f => f.Name.EndsWith(".pdf"));
        // Factures held only pdf files, and the comparison did not list it: gone
        Assert.DoesNotContain(preview.Roots, r => r.Name == "Factures");
        Assert.Contains(preview.Files(), f => f.Name == "maquette.png");
        Assert.Equal(SyncAction.Skip, notes.Action);
        Assert.Equal(Items.Count(i => !i.Path.EndsWith(".pdf")), preview.Files().Count());
    }

    [Fact]
    public void Exclude_Folder_DropsItAndWhatItHolds()
    {
        var preview = new ComparePreview(Job, Items);

        Assert.True(preview.Exclude(new ExcludePattern(ExcludeKind.Folder, "Projets/VibeClone")));

        Assert.Equal(["Projets/", "Projets/ancien-projet.zip"], Paths(preview).Where(p => p.StartsWith("Projets")));
    }

    [Fact]
    public void Exclude_FolderName_AnyDepth()
    {
        var preview = new ComparePreview(Job, Items);

        preview.Exclude(new ExcludePattern(ExcludeKind.FolderName, "2025"));

        Assert.DoesNotContain(Paths(preview), p => p.Contains("2025"));
        Assert.Contains("Factures/2026/facture-octobre.pdf", Paths(preview));
    }

    [Fact]
    public void Exclude_File_ThatOneOnly_PlanWithoutIt()
    {
        var preview = new ComparePreview(Job, Items);

        preview.Exclude(new ExcludePattern(ExcludeKind.File, "Projets/VibeClone/maquette.png"));

        Assert.DoesNotContain(Paths(preview), p => p.EndsWith("maquette.png"));
        Assert.DoesNotContain(Maquette, preview.Plan()!);
        Assert.Equal(ByPath(SyncActions.Plan(Items, SyncMode.Sync).Except([Maquette])), ByPath(preview.Plan()!));
    }

    [Fact]
    public void Exclude_NothingMatches_False_TreeUnchanged()
    {
        var preview = new ComparePreview(Job, Items);
        var before = Paths(preview);

        Assert.False(preview.Exclude(new ExcludePattern(ExcludeKind.Extension, "exe")));

        Assert.Equal(before, Paths(preview));
    }

    [Fact]
    public void Exclude_ListedFolderEmptied_StaysAsAnEmptyFolderWithItsDefaultAction()
    {
        var preview = new ComparePreview(Job, [
            CompareItem.Folder("photos/", onLeft: true, onRight: false),
            new CompareItem("photos/a.jpg", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date),
            new CompareItem("photos/b.jpg", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date),
            new CompareItem("docs/c.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date),
        ]);

        preview.Exclude(new ExcludePattern(ExcludeKind.Extension, "jpg"));

        var photos = preview.Roots.Single(r => r.Name == "photos");
        Assert.True(photos.IsLeaf);
        Assert.Equal(SyncAction.CopyToRight, photos.Action);
        Assert.Equal(SyncAction.CopyToRight, photos.DefaultAction);
        Assert.Contains(new FileTransfer("photos/", SyncAction.CopyToRight), preview.Plan()!);
    }

    [Fact]
    public void Exclude_UnlistedFoldersEmptied_GoWithTheirParents()
    {
        var preview = new ComparePreview(Job, [
            new CompareItem("a/b/c.jpg", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date),
            new CompareItem("d.txt", CompareState.LeftOnly, LeftSize: 1, LeftDate: Date),
        ]);

        preview.Exclude(new ExcludePattern(ExcludeKind.FileName, "c.jpg"));

        Assert.Equal(["d.txt"], Paths(preview));
    }

    [Fact]
    public void Exclude_FilesDoneElsewhereStillMarkedByLaterReports()
    {
        var preview = new ComparePreview(Job, Items);

        preview.Exclude(new ExcludePattern(ExcludeKind.Extension, "pdf"));

        Assert.True(preview.Tracker.MarkDone([Maquette]));
        Assert.False(preview.Tracker.MarkDone([new FileTransfer("Factures/2026/facture-novembre.pdf", SyncAction.CopyToRight)]));
    }
}
