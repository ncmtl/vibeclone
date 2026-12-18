using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Services.Jobs;
using VibeClone.Services.Settings;
using VibeClone.Views.Dialogs;
using VibeClone.Views.Main;
using VibeClone.Views.Main.JobDetail;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView: start, create, edit, duplicate and delete jobs.</summary>
public sealed class MainViewJobsTests : MainViewTestBase
{
    // ------------------------------------------------------------------ Start

    [AvaloniaFact]
    public void NoJobs_EmptyStateAndNothingWritten()
    {
        Start();

        AssertEmptyState();
        Assert.Empty(ListedJobs);
        Assert.Equal("0 job", Find<TextBlock>(JobList, "lblSummary").Text);
        Assert.False(File.Exists(new JobStore(_folder).FilePath));
    }

    [AvaloniaFact]
    public void SavedJobs_ListedAndFirstShown()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));

        Start();

        Assert.Equal(["Photos", "Documents"], ListedJobs.Select(j => j.Definition.Name));
        Assert.Equal("2 jobs", Find<TextBlock>(JobList, "lblSummary").Text);
        AssertShowsDetailsOf(ListedJobs[0]);
        Assert.Equal(@"C:\Photos", InDetail<TextBox>("txtSource").Text);
    }

    // ------------------------------------------------------------------ Create

    [AvaloniaFact]
    public void CreateFromEmptyState_JobShownSelectedAndSaved()
    {
        Start();

        Click(Find<Button>(NoJob, "btnCreateJob"));

        var job = Assert.Single(ListedJobs);
        Assert.Equal("Nouveau job", job.Definition.Name);
        AssertShowsDetailsOf(job);
        Assert.True(InDetail<TextBox>("txtJobName").IsFocused);
        Assert.Equal(["Nouveau job"], SavedNames());
    }

    [AvaloniaFact]
    public void CreateFromList_AddedAtTheEndAndSelected()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Click(Find<Button>(JobList, "btnNewJob"));

        Assert.Equal(["Photos", "Nouveau job"], ListedJobs.Select(j => j.Definition.Name));
        AssertShowsDetailsOf(ListedJobs[1]);
        Assert.Equal(["Photos", "Nouveau job"], SavedNames());
    }

    // ------------------------------------------------------------------ Edit

    [AvaloniaFact]
    public void EditName_ListUpdatedAndSaved()
    {
        Start();
        Click(Find<Button>(NoJob, "btnCreateJob"));

        TypeInDetail("txtJobName", "Mes photos");

        var job = Assert.Single(ListedJobs);
        Assert.Equal("Mes photos", job.Definition.Name);
        Assert.Contains("Mes photos", ItemTexts(job));
        Assert.Equal(["Mes photos"], SavedNames());
    }

    [AvaloniaFact]
    public void EditMode_ListSubtitleUpdated()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        InDetail<RadioButton>("rdoSync").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(ItemTexts(ListedJobs[0]), t => t!.StartsWith(JobDisplay.ModeLabel(SyncMode.Sync)));
        Assert.Equal(SyncMode.Sync, new JobStore(_folder).LoadAll().Jobs[0].Definition.Mode);
    }

    [AvaloniaFact]
    public void Edits_KeptAfterRestart()
    {
        Start();
        Click(Find<Button>(NoJob, "btnCreateJob"));
        TypeInDetail("txtJobName", "Musique");
        TypeInDetail("txtSource", @"C:\Musique");
        InDetail<CheckBox>("chkExcludeDev").IsChecked = true;

        Restart();

        var job = Assert.Single(ListedJobs);
        AssertShowsDetailsOf(job);
        Assert.Equal(@"C:\Musique", InDetail<TextBox>("txtSource").Text);
        Assert.True(InDetail<CheckBox>("chkExcludeDev").IsChecked);
    }

    [AvaloniaFact]
    public void EditThenSwitchJob_EachJobKeepsItsValues()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();
        var (photos, documents) = (ListedJobs[0], ListedJobs[1]);

        TypeInDetail("txtSource", @"E:\Photos");
        Select(documents);

        AssertShowsDetailsOf(documents);
        Assert.Equal(@"C:\Docs", InDetail<TextBox>("txtSource").Text);
        Select(photos);
        Assert.Equal(@"E:\Photos", InDetail<TextBox>("txtSource").Text);
    }

    // ------------------------------------------------------------------ Reorder

    [AvaloniaFact]
    public void MoveJob_OrderSaved_SameJobShown_KeptAfterRestart()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"), ("Musique", @"C:\Music"));
        Start();
        var photos = ListedJobs[0];
        JobListBox.Items.OfType<ListBoxItem>().First().Focus();

        _window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        _window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Documents", "Musique", "Photos"], ListedJobs.Select(j => j.Definition.Name));
        Assert.Equal(["Documents", "Musique", "Photos"], SavedNames());
        AssertShowsDetailsOf(photos);

        Restart();

        Assert.Equal(["Documents", "Musique", "Photos"], ListedJobs.Select(j => j.Definition.Name));
    }

    // ------------------------------------------------------------------ Duplicate

    [AvaloniaFact]
    public void Duplicate_CopySelectedAndSaved()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        ClickMenu("mnuDuplicate");

        Assert.Equal(["Photos", "Photos (copie)"], ListedJobs.Select(j => j.Definition.Name));
        var copy = ListedJobs[1];
        AssertShowsDetailsOf(copy);
        Assert.Equal(@"C:\Photos", copy.Definition.Source);
        Assert.NotEqual(ListedJobs[0].Definition.Id, copy.Definition.Id);
        Assert.Equal(["Photos", "Photos (copie)"], SavedNames());
    }

    // ------------------------------------------------------------------ rclone command

    private TextBox CommandBox => InDetail<TextBox>("txtCommand");

    [AvaloniaFact]
    public void Command_OfTheShownJob_ReadOnly()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        Assert.Equal(@"fake-rclone C:\Photos D:\Backup", CommandBox.Text);
        Assert.True(CommandBox.IsReadOnly);
    }

    [AvaloniaFact]
    public void Command_FollowsEdits()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        TypeInDetail("txtSource", @"E:\Photos");

        Assert.Equal(@"fake-rclone E:\Photos D:\Backup", CommandBox.Text);
    }

    [AvaloniaFact]
    public void Command_FollowsTheSelectedJob()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();

        Select(ListedJobs[1]);

        Assert.Equal(@"fake-rclone C:\Docs D:\Backup", CommandBox.Text);
    }

    [AvaloniaFact]
    public void Command_NewJob()
    {
        Start();
        Click(Find<Button>(NoJob, "btnCreateJob"));

        Assert.Equal("fake-rclone <source> <destination>", CommandBox.Text);
    }

    // ------------------------------------------------------------------ Delete

    [AvaloniaFact]
    public void Delete_OtherJobShownAndSaved()
    {
        WriteJobs(("Photos", @"C:\Photos"), ("Documents", @"C:\Docs"));
        Start();

        ClickMenu("mnuDelete");

        var remaining = Assert.Single(ListedJobs);
        Assert.Equal("Documents", remaining.Definition.Name);
        AssertShowsDetailsOf(remaining);
        Assert.Equal(["Documents"], SavedNames());
    }

    [AvaloniaFact]
    public void Delete_ItsBidirectionalHistoryDeleted()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        var id = ListedJobs[0].Definition.Id;
        var workDir = JobStore.BisyncWorkDir(_folder, id, @"C:\Photos", "dest");
        Directory.CreateDirectory(workDir);
        File.WriteAllText(Path.Combine(workDir, "s.path1.lst"), "# bisync listing v1");

        ClickMenu("mnuDelete");

        Assert.False(Directory.Exists(Path.Combine(_folder, "bisync", id.ToString())));
    }

    [AvaloniaFact]
    public void DeleteLastJob_EmptyStateAndSaved()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();

        ClickMenu("mnuDelete");

        Assert.Empty(ListedJobs);
        AssertEmptyState();
        Assert.Equal("0 job", Find<TextBlock>(JobList, "lblSummary").Text);
        Assert.Empty(SavedNames());
    }

    [AvaloniaFact]
    public void DeleteThenCreate_FromEmptyState()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start();
        ClickMenu("mnuDelete");

        Click(Find<Button>(NoJob, "btnCreateJob"));

        AssertShowsDetailsOf(Assert.Single(ListedJobs));
        Assert.Equal(["Nouveau job"], SavedNames());
    }
}
