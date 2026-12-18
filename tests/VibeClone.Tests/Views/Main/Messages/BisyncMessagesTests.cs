using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main.Messages;

public class BisyncMessagesTests
{
    [Fact]
    public void ExclusionsRemoved_One()
    {
        var (heading, message) = BisyncMessages.ExclusionsRemoved(["*.jpg"]);

        Assert.Equal("Exclusion retirée d'un job bidirectionnel", heading);
        Assert.StartsWith("« *.jpg » n'est plus exclu. À la prochaine exécution, rclone bisync", message);
        Assert.Contains(".conflict1 et .conflict2", message);
        Assert.Contains("ils reviennent", message);
    }

    [Fact]
    public void ExclusionsRemoved_Several()
    {
        var (heading, message) = BisyncMessages.ExclusionsRemoved(["*.jpg", "Fichiers système"]);

        Assert.Equal("Exclusions retirées d'un job bidirectionnel", heading);
        Assert.StartsWith("« *.jpg », « Fichiers système » ne sont plus exclus.", message);
    }
}
