using VibeClone.Views.Main.Messages;

namespace VibeClone.Tests.Views.Main.Messages;

public class CloseMessagesTests
{
    [Fact]
    public void JobsRunning_One()
    {
        var (heading, message) = CloseMessages.JobsRunning(["Photos"]);

        Assert.Equal("Un job est en cours", heading);
        Assert.StartsWith("• Photos\n\n", message);
        Assert.Contains("il sera arrêté", message);
    }

    [Fact]
    public void JobsRunning_Several_AllNamed()
    {
        var (heading, message) = CloseMessages.JobsRunning(["Photos", "Documents"]);

        Assert.Equal("2 jobs sont en cours", heading);
        Assert.StartsWith("• Photos\n• Documents\n\n", message);
        Assert.Contains("ils seront arrêtés", message);
    }
}
