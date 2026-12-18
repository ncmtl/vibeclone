using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Views.Dialogs;

namespace VibeClone.Tests.Views.Main;

/// <summary>Bidirectional jobs: the warning shown when exclusions are removed from a job rclone bisync has already run.</summary>
public class MainViewBisyncTests : MainViewTestBase
{
    private BackupJob StartWithBisyncJob(bool hasRun)
    {
        Directory.CreateDirectory(_folder);
        var def = new JobDefinition { Name = "Bidi", Source = @"C:\Docs", Destination = @"D:\Docs", Mode = SyncMode.Bisync };
        def.Exclude.AddRange(["*.jpg", "*.tmp"]);
        new JobStore(_folder).SaveAll([new BackupJob(def)]);
        if (hasRun)
        {
            var workDir = JobStore.BisyncWorkDir(_folder, def.Id, def.Source, def.Destination);
            Directory.CreateDirectory(workDir);
            File.WriteAllText(Path.Combine(workDir, "C__Docs..D__Docs.path1.lst"), "# bisync listing v1");
        }
        Start();
        return JobDetail.CurrentJob!;
    }

    [AvaloniaFact]
    public void ExclusionRemoved_JobAlreadyRun_Warned()
    {
        StartWithBisyncJob(hasRun: true);

        TypeInDetail("txtExclude", "*.tmp");

        Assert.Equal("Exclusion retirée d'un job bidirectionnel", DialogHeading());
        var message = Assert.IsType<MessageDialog>(Assert.Single(_window.OwnedWindows)).FindControl<TextBlock>("lblMessage")!.Text;
        Assert.StartsWith("« *.jpg » n'est plus exclu.", message);
        Assert.Equal(["*.tmp"], SavedJob().Exclude);
    }

    [AvaloniaFact]
    public void ExclusionRemoved_NeverRun_NoWarning()
    {
        StartWithBisyncJob(hasRun: false);

        TypeInDetail("txtExclude", "*.tmp");

        Assert.Empty(_window.OwnedWindows);
    }

    [AvaloniaFact]
    public void ExclusionAdded_NoWarning()
    {
        StartWithBisyncJob(hasRun: true);

        TypeInDetail("txtExclude", "*.jpg\n*.tmp\n*.bak");

        Assert.Empty(_window.OwnedWindows);
    }

    [AvaloniaFact]
    public void ExcludeAlsoBoxUnchecked_Warned()
    {
        StartWithBisyncJob(hasRun: true);

        InDetail<CheckBox>("chkExcludeSystem").IsChecked = false;

        Assert.Equal("Exclusion retirée d'un job bidirectionnel", DialogHeading());
    }

    private JobDefinition SavedJob() => new JobStore(_folder).LoadAll().Jobs.Single().Definition;
}
