using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using VibeClone.Rclone;
using VibeClone.Tests.Localization;
using VibeClone.Views.Main.JobDetail.Compare;

namespace VibeClone.Tests.Views.Main;

/// <summary>MainView in English: no French text left on any screen.</summary>
public sealed class MainViewLanguageTests : MainViewTestBase, IDisposable
{
    private readonly IDisposable _language = TestLanguage.Use("en");

    void IDisposable.Dispose()
    {
        _language.Dispose();
        Dispose();
    }

    /// <summary>Texts, labels, placeholders and tooltips of all the views, shown or not.</summary>
    private List<string> Texts() => _view.GetLogicalDescendants().OfType<Control>().SelectMany(c => new object?[]
        {
            (c as TextBlock)?.Text, (c as TextBox)?.PlaceholderText, (c as ContentControl)?.Content,
            (c as HeaderedContentControl)?.Header, ToolTip.GetTip(c),
        }).OfType<string>().Where(t => t != "Français").ToList(); // choice of the Language setting

    private void AssertNoFrench() => Assert.DoesNotContain(Texts(), t =>
        Regex.IsMatch(t, @"[éèêàçùôî«»]|\b(le|la|les|des|un|une|pour|dans|est|fichiers?|dossier|aucun)\b", RegexOptions.IgnoreCase));

    [AvaloniaFact]
    public void AllScreens_InEnglish()
    {
        WriteJobs(("Photos", @"C:\Photos"));
        Start(rclone: new FakeRclone { Items = [CompareItem.Folder("new", onLeft: true, onRight: false)] });
        AssertNoFrench();

        Click(InDetail<Button>("btnPreview"));
        Assert.NotNull(Find<CompareView>(JobDetail, "ctlCompare").Preview);
        AssertNoFrench();

        Click(InDetail<Button>("btnRun"));
        AssertNoFrench();
        _rclone.Runs.Single().End(new RunOutcome(RunOutcomeKind.Completed));
        Dispatcher.UIThread.RunJobs();
        AssertNoFrench();
        Assert.Contains("Run", string.Join("|", Texts()));

        Click(Find<Button>(JobList, "btnSettings"));
        AssertNoFrench();
    }
}
