using VibeClone.Rclone;
using VibeClone.Rclone.Mock;
using VibeClone.Services.Jobs;
using VibeClone.Views.Main.JobDetail;

namespace VibeClone.Tests.Views.Main.JobDetail;

/// <summary>JobPreviews: the preview of each job, kept while other jobs are displayed.</summary>
public sealed class JobPreviewsTests
{
    private static readonly IReadOnlyList<CompareItem> Items = RcloneMockData.Small(DateTime.Now);
    private static readonly FileTransfer Maquette = new("Projets/VibeClone/maquette.png", SyncAction.CopyToRight);

    private readonly JobPreviews _previews = new();
    private readonly BackupJob _photos = new(new JobDefinition { Name = "Photos", Source = @"C:\Photos", Mode = SyncMode.Sync });
    private readonly BackupJob _documents = new(new JobDefinition { Name = "Documents", Source = @"C:\Docs" });

    [Fact]
    public void NoComparison_NoPreview_NoPlan()
    {
        Assert.Null(_previews.For(_photos));
        Assert.Null(_previews.Plan(_photos));
        Assert.False(_previews.MarkDone(_photos, [Maquette]));
        _previews.EndRun(_photos, completed: true); // nothing to do, no error
        Assert.Null(_previews.For(_photos));
    }

    // ------------------------------------------------------------------ Comparing

    [Fact]
    public void ComparingSince_NotStarted_Null()
    {
        Assert.Null(_previews.ComparingSince(_photos));
        _previews.EndCompare(_photos); // not started: no error
        Assert.Null(_previews.ComparingSince(_photos));
    }

    [Fact]
    public void StartCompare_ThatJobOnly_SinceThen()
    {
        var since = new DateTime(2026, 12, 13, 10, 0, 0);

        _previews.StartCompare(_photos, since);

        Assert.Equal(since, _previews.ComparingSince(_photos));
        Assert.Null(_previews.ComparingSince(_documents));
    }

    [Fact]
    public void EndCompare_NoLongerComparing_PreviewKept()
    {
        var preview = _previews.Set(_photos, Items);
        _previews.StartCompare(_photos, DateTime.Now);

        _previews.EndCompare(_photos);

        Assert.Null(_previews.ComparingSince(_photos));
        Assert.Same(preview, _previews.For(_photos));
    }

    [Fact]
    public void Set_ThePreviewOfThatJobOnly()
    {
        var preview = _previews.Set(_photos, Items);

        Assert.Same(preview, _previews.For(_photos));
        Assert.Equal(@"C:\Photos", preview.Source);
        Assert.Null(_previews.For(_documents));
    }

    [Fact]
    public void Set_Again_ReplacesThePreview_FilesDoneForgotten()
    {
        var first = _previews.Set(_photos, Items);
        _previews.MarkDone(_photos, [Maquette]);

        var second = _previews.Set(_photos, Items);

        Assert.NotSame(first, second);
        Assert.Contains(Maquette, _previews.Plan(_photos)!);
    }

    [Fact]
    public void Plan_TheJobsPreviewPlan()
    {
        _previews.Set(_photos, Items);

        Assert.Equal(SyncActions.Plan(Items, SyncMode.Sync).OrderBy(t => t.Path), _previews.Plan(_photos)!.OrderBy(t => t.Path));
    }

    [Fact]
    public void MarkDone_InThatJobsPreview_LeavesThePlan()
    {
        _previews.Set(_photos, Items);
        _previews.Set(_documents, Items);

        Assert.True(_previews.MarkDone(_photos, [Maquette]));

        Assert.DoesNotContain(Maquette, _previews.Plan(_photos)!);
        Assert.Contains(Maquette, _previews.Plan(_documents)!);
    }

    [Fact]
    public void EndRun_Stopped_ResumeWithTheFilesLeft()
    {
        _previews.Set(_photos, Items);
        _previews.MarkDone(_photos, [Maquette]);

        _previews.EndRun(_photos, completed: false);

        Assert.True(_previews.For(_photos)!.CanResume);
        Assert.DoesNotContain(Maquette, _previews.Plan(_photos)!);
    }

    [Fact]
    public void EndRun_Completed_NoPlan_PreviewStillShown()
    {
        _previews.Set(_photos, Items);

        _previews.EndRun(_photos, completed: true);

        Assert.NotNull(_previews.For(_photos));
        Assert.Null(_previews.Plan(_photos));
    }

    [Fact]
    public void Forget_ThatJobOnly()
    {
        _previews.Set(_photos, Items);
        _previews.Set(_documents, Items);

        _previews.Forget(_photos);

        Assert.Null(_previews.For(_photos));
        Assert.NotNull(_previews.For(_documents));
        _previews.Forget(_photos); // already forgotten: no error
    }
}
