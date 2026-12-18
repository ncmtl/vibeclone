using VibeClone.Rclone;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main.Messages;

public class RcloneDisplayTests
{
    private const string Exe = @"C:\Outils\rclone.exe";

    private static RcloneInfo Ready(bool configured = false) => new(RcloneState.Ready, Exe, configured, new Version(1, 68, 2));

    [Theory]
    [InlineData(1, 68, 2, "v1.68.2")]
    [InlineData(1, 70, 0, "v1.70.0")]
    public void VersionText_ThreeParts(int major, int minor, int patch, string expected)
    {
        Assert.Equal(expected, RcloneDisplay.VersionText(new Version(major, minor, patch)));
    }

    [Fact]
    public void VersionText_TwoParts()
    {
        Assert.Equal("v1.66", RcloneDisplay.VersionText(new Version(1, 66)));
    }

    // ------------------------------------------------------------------ Summary

    [Fact]
    public void Summary_EachState()
    {
        Assert.Equal("rclone · vérification…", RcloneDisplay.Summary(null));
        Assert.Equal("rclone v1.68.2 · prêt", RcloneDisplay.Summary(Ready()));
        Assert.Equal("rclone introuvable", RcloneDisplay.Summary(new RcloneInfo(RcloneState.NotFound)));
        Assert.Equal("rclone v1.60.1 · trop ancien",
            RcloneDisplay.Summary(new RcloneInfo(RcloneState.TooOld, Exe, Version: new Version(1, 60, 1), RequiredVersion: new Version(1, 70))));
        Assert.Equal("rclone inutilisable",
            RcloneDisplay.Summary(new RcloneInfo(RcloneState.Unusable, Exe, Failure: RcloneFailure.Timeout)));
    }

    // ------------------------------------------------------------------ Problem

    [Fact]
    public void Problem_NoneWhenReadyOrChecking()
    {
        Assert.Null(RcloneDisplay.Problem(null));
        Assert.Null(RcloneDisplay.Problem(Ready()));
    }

    [Fact]
    public void Problem_NotFoundAutomatically_ExplainsHowToInstall()
    {
        var (heading, message) = RcloneDisplay.Problem(new RcloneInfo(RcloneState.NotFound))!.Value;

        Assert.Equal("rclone introuvable", heading);
        Assert.Contains("introuvable dans le PATH", message);
        Assert.Contains(RcloneDisplay.DownloadUrl, message);
        Assert.Contains("winget install Rclone.Rclone", message);
    }

    [Fact]
    public void Problem_ConfiguredFileMissing_ShowsPath()
    {
        var (heading, message) = RcloneDisplay.Problem(new RcloneInfo(RcloneState.NotFound, Exe, IsConfigured: true))!.Value;

        Assert.Equal("rclone introuvable", heading);
        Assert.Contains("indiqué dans les paramètres n'existe pas", message);
        Assert.Contains(Exe, message);
    }

    [Fact]
    public void Problem_TooOld_ShowsBothVersions()
    {
        var (heading, message) = RcloneDisplay.Problem(new RcloneInfo(RcloneState.TooOld, Exe, Version: new Version(1, 60, 1), RequiredVersion: new Version(1, 70)))!.Value;

        Assert.Equal("rclone trop ancien", heading);
        Assert.Contains("v1.70 ou plus récent", message);
        Assert.Contains("v1.60.1", message);
        Assert.Contains("rclone selfupdate", message);
        Assert.Contains(Exe, message);
    }

    [Fact]
    public void Problem_Unusable_ShowsPathAndReason()
    {
        var info = new RcloneInfo(RcloneState.Unusable, Exe, Failure: RcloneFailure.ExitCode, Detail: "2");

        var (heading, message) = RcloneDisplay.Problem(info)!.Value;

        Assert.Equal("rclone inutilisable", heading);
        Assert.Contains(Exe, message);
        Assert.Contains("code d'erreur 2", message);
    }

    // ------------------------------------------------------------------ Failure

    [Theory]
    [InlineData(RcloneFailure.StartFailed, "Accès refusé", "n'a pas pu être lancé : Accès refusé")]
    [InlineData(RcloneFailure.Timeout, null, "n'a pas répondu à temps")]
    [InlineData(RcloneFailure.ExitCode, "1", "code d'erreur 1")]
    [InlineData(RcloneFailure.UnrecognizedOutput, "Usage: tool", "ne semble pas être rclone. Réponse reçue : « Usage: tool »")]
    [InlineData(RcloneFailure.UnrecognizedOutput, null, "ne semble pas être rclone (aucune réponse)")]
    public void FailureText_EachFailure(RcloneFailure failure, string? detail, string expected)
    {
        var info = new RcloneInfo(RcloneState.Unusable, Exe, Failure: failure, Detail: detail);

        Assert.Contains(expected, RcloneDisplay.FailureText(info));
    }

    // ------------------------------------------------------------------ Settings status

    [Fact]
    public void SettingsStatus_Checking()
    {
        Assert.Equal("Vérification de rclone…", RcloneDisplay.SettingsStatus(null));
    }

    [Fact]
    public void SettingsStatus_ReadyAutomatic_ShowsPath()
    {
        var status = RcloneDisplay.SettingsStatus(Ready());

        Assert.StartsWith("✓ rclone v1.68.2 trouvé automatiquement", status);
        Assert.Contains(Exe, status);
    }

    [Fact]
    public void SettingsStatus_ReadyConfigured_VersionOnly()
    {
        Assert.Equal("✓ rclone v1.68.2", RcloneDisplay.SettingsStatus(Ready(configured: true)));
    }

    [Fact]
    public void SettingsStatus_Problems()
    {
        Assert.Equal("✕ Ce fichier n'existe pas.",
            RcloneDisplay.SettingsStatus(new RcloneInfo(RcloneState.NotFound, Exe, IsConfigured: true)));
        Assert.Contains("introuvable dans le PATH",
            RcloneDisplay.SettingsStatus(new RcloneInfo(RcloneState.NotFound)));
        Assert.Contains("v1.60.1 est trop ancien : v1.70 ou plus récent",
            RcloneDisplay.SettingsStatus(new RcloneInfo(RcloneState.TooOld, Exe, Version: new Version(1, 60, 1), RequiredVersion: new Version(1, 70))));
        Assert.Contains("n'a pas répondu à temps",
            RcloneDisplay.SettingsStatus(new RcloneInfo(RcloneState.Unusable, Exe, Failure: RcloneFailure.Timeout)));
    }
}
