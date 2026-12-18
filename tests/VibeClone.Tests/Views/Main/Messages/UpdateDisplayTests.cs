using VibeClone.Services.Updates;
using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main.Messages;

public class UpdateDisplayTests
{
    [Fact]
    public void VersionText()
    {
        Assert.Equal("Version installée : 1.2.0", UpdateDisplay.VersionText("1.2.0"));
    }

    [Theory]
    [InlineData("1.2.0", "v1.2.0")]
    [InlineData("0.0.0-dev", "v0.0.0-dev")]
    [InlineData("2.0.0-beta.1", "v2.0.0-beta.1")]
    public void ShortVersionText(string version, string expected)
    {
        Assert.Equal(expected, UpdateDisplay.ShortVersionText(version));
    }

    [Fact]
    public void SidebarAvailable_VersionAndTip()
    {
        Assert.Equal(new UpdateButtonDisplay("⬆  Mise à jour 1.3.0 disponible", "Installer la version 1.3.0 et redémarrer VibeClone"),
            UpdateDisplay.SidebarAvailable("1.3.0"));
    }

    [Fact]
    public void SidebarDownloading_VersionPercentAndTip()
    {
        var button = UpdateDisplay.SidebarDownloading("1.3.0", 42);

        Assert.Equal("⬇  Téléchargement de 1.3.0… 42 %", button.Text);
        Assert.Equal("Téléchargement de la version 1.3.0 de VibeClone. Cliquer pour suivre le téléchargement dans les paramètres.", button.Tip);
    }

    [Fact]
    public void SidebarReady_SaysItIsInstalledOnExit()
    {
        var button = UpdateDisplay.SidebarReady("1.3.0");

        Assert.Equal("⬆  Redémarrer pour installer 1.3.0", button.Text);
        Assert.Equal("La version 1.3.0 sera installée à la fermeture de VibeClone. Cliquer pour l'installer maintenant et redémarrer.", button.Tip);
    }

    [Fact]
    public void Ready_InstalledOnExit_CanInstallNow()
    {
        Assert.Equal(new UpdateStatusDisplay("La version 1.3.0 est téléchargée : elle sera installée à la fermeture de VibeClone.", CanInstall: true),
            UpdateDisplay.Ready("1.3.0"));
    }

    [Fact]
    public void NotChecked_NothingShown()
    {
        Assert.Equal(new UpdateStatusDisplay(""), UpdateDisplay.NotChecked);
    }

    [Fact]
    public void Checking_Busy()
    {
        Assert.True(UpdateDisplay.Checking.IsBusy);
        Assert.False(UpdateDisplay.Checking.CanInstall);
        Assert.NotEmpty(UpdateDisplay.Checking.Text);
    }

    [Fact]
    public void CheckResult_Available_VersionAndInstallButton()
    {
        var status = UpdateDisplay.CheckResult(new(UpdateCheckState.Available, Version: "1.3.0"));

        Assert.Equal("La version 1.3.0 est disponible.", status.Text);
        Assert.True(status.CanInstall);
        Assert.False(status.IsError);
        Assert.False(status.IsBusy);
    }

    [Fact]
    public void CheckResult_Failed_ErrorShown()
    {
        var status = UpdateDisplay.CheckResult(new(UpdateCheckState.Failed, Error: "Serveur injoignable"));

        Assert.Equal("Impossible de rechercher les mises à jour : Serveur injoignable", status.Text);
        Assert.True(status.IsError);
        Assert.False(status.CanInstall);
    }

    [Theory]
    [InlineData(UpdateCheckState.NotInstalled, "programme d'installation")]
    [InlineData(UpdateCheckState.NoSource, "où trouver les mises à jour")]
    [InlineData(UpdateCheckState.UpToDate, "VibeClone est à jour.")]
    public void CheckResult_NothingToInstall(UpdateCheckState state, string expectedText)
    {
        var status = UpdateDisplay.CheckResult(new(state));

        Assert.Contains(expectedText, status.Text);
        Assert.False(status.CanInstall);
        Assert.False(status.IsError);
        Assert.False(status.IsBusy);
    }

    [Fact]
    public void Downloading_PercentAndBusy()
    {
        var status = UpdateDisplay.Downloading("1.3.0", 42);

        Assert.Equal("Téléchargement de la version 1.3.0… 42 %", status.Text);
        Assert.True(status.IsBusy);
    }

    [Fact]
    public void DownloadFailed_ErrorAndCanRetry()
    {
        var status = UpdateDisplay.DownloadFailed("1.3.0", "Délai dépassé");

        Assert.Equal("Impossible de télécharger la version 1.3.0 : Délai dépassé", status.Text);
        Assert.True(status.IsError);
        Assert.True(status.CanInstall);
        Assert.False(status.IsBusy);
    }

    [Fact]
    public void Installing_Busy()
    {
        var status = UpdateDisplay.Installing("1.3.0");

        Assert.Contains("1.3.0", status.Text);
        Assert.Contains("redémarrer", status.Text);
        Assert.True(status.IsBusy);
    }

    [Fact]
    public void InstallFailed_ErrorAndCanRetry()
    {
        var status = UpdateDisplay.InstallFailed("1.3.0", "Update.exe introuvable");

        Assert.Equal("Impossible d'installer la version 1.3.0 : Update.exe introuvable", status.Text);
        Assert.True(status.IsError);
        Assert.True(status.CanInstall);
    }
}
