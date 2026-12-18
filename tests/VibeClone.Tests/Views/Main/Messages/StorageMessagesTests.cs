using VibeClone.Services.Jobs;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main.Messages;

public class StorageMessagesTests
{
    [Fact]
    public void LoadIssues_None_NoMessage()
    {
        Assert.Null(StorageMessages.LoadIssues([]));
    }

    [Theory]
    [InlineData(LoadIssueKind.JobsFileUnreadable, "Fichier des jobs illisible", "liste vide")]
    [InlineData(LoadIssueKind.JobsSkipped, "Jobs illisibles", "1 job illisible n'a pas été chargé")]
    [InlineData(LoadIssueKind.RunsFileUnreadable, "Historique illisible", "sans leur historique")]
    [InlineData(LoadIssueKind.RunsSkipped, "Historique illisible", "L'historique d'un job est illisible")]
    public void LoadIssues_One_SpecificHeadingAndText(LoadIssueKind kind, string heading, string text)
    {
        var message = StorageMessages.LoadIssues([new LoadIssue(kind, @"C:\data\saved.json")])!.Value;

        Assert.Equal(heading, message.Heading);
        Assert.Contains(text, message.Message);
        Assert.Contains(@"C:\data\saved.json", message.Message);
    }

    [Fact]
    public void LoadIssues_Plural_WhenSeveralEntries()
    {
        Assert.Contains("3 jobs illisibles n'ont pas été chargés", StorageMessages.Describe(new(LoadIssueKind.JobsSkipped, "f", 3)));
        Assert.Contains("Ils ont été conservés", StorageMessages.Describe(new(LoadIssueKind.JobsSkipped, "f", 3)));
        Assert.Contains("L'historique de 2 jobs est illisible", StorageMessages.Describe(new(LoadIssueKind.RunsSkipped, "f", 2)));
    }

    [Fact]
    public void LoadIssues_Several_GeneralHeadingAndAllTexts()
    {
        var message = StorageMessages.LoadIssues([
            new LoadIssue(LoadIssueKind.JobsSkipped, "jobs.skipped.json", 2),
            new LoadIssue(LoadIssueKind.RunsFileUnreadable, "runs.unreadable.json"),
        ])!.Value;

        Assert.Equal("Problèmes au chargement des jobs", message.Heading);
        Assert.Contains("jobs.skipped.json", message.Message);
        Assert.Contains("runs.unreadable.json", message.Message);
    }

    // ------------------------------------------------------------------ Unreadable files, failed saves

    [Fact]
    public void JobsUnreadable_ErrorThenNothingSavedThenFolder()
    {
        var (heading, message) = StorageMessages.JobsUnreadable("Accès refusé.", @"C:\data");

        Assert.Equal("Impossible de lire les jobs", heading);
        Assert.StartsWith("Accès refusé.\n\n", message);
        Assert.Contains("ne seront pas enregistrées", message);
        Assert.EndsWith(@"Dossier : C:\data", message);
    }

    [Fact]
    public void SettingsMovedAside_DefaultsAndWhereTheOldFileIs()
    {
        var (heading, message) = StorageMessages.SettingsMovedAside(@"C:\data\settings.unreadable.json");

        Assert.Equal("Paramètres illisibles", heading);
        Assert.Contains("paramètres par défaut", message);
        Assert.EndsWith("conservé ici :\n" + @"C:\data\settings.unreadable.json", message);
    }

    [Fact]
    public void SettingsUnreadable_DefaultsNotSaved()
    {
        var (heading, message) = StorageMessages.SettingsUnreadable("Disque absent.", @"C:\data\settings.json");

        Assert.Equal("Impossible de lire les paramètres", heading);
        Assert.StartsWith("Disque absent.\n\n", message);
        Assert.Contains("ne seront pas enregistrés", message);
        Assert.EndsWith(@"Fichier : C:\data\settings.json", message);
    }

    [Fact]
    public void JobsNotSaved_KeptInMemoryRetriedLater()
    {
        var (heading, message) = StorageMessages.JobsNotSaved("Disque plein.", @"C:\data");

        Assert.Equal("Impossible d'enregistrer les jobs", heading);
        Assert.StartsWith("Disque plein.\n\n", message);
        Assert.Contains("retenté à la prochaine modification", message);
        Assert.EndsWith(@"Dossier : C:\data", message);
    }

    [Fact]
    public void JobsNotSavedOnClose_QuittingLosesChanges()
    {
        var (heading, message) = StorageMessages.JobsNotSavedOnClose("Disque plein.");

        Assert.Equal("Impossible d'enregistrer les jobs", heading);
        Assert.Equal("Disque plein.\n\nSi vous quittez maintenant, les dernières modifications seront perdues.", message);
    }

    [Fact]
    public void SettingsNotSaved_AppliedUntilClosed()
    {
        var (heading, message) = StorageMessages.SettingsNotSaved("Accès refusé.", @"C:\data\settings.json");

        Assert.Equal("Impossible d'enregistrer les paramètres", heading);
        Assert.Contains("tant que VibeClone reste ouvert", message);
        Assert.EndsWith(@"Fichier : C:\data\settings.json", message);
    }
}
