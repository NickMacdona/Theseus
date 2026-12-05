using Theseus.App.ViewModels;

namespace Theseus.Tests.ViewModels;

/// <summary>The project view's Overview report and Ask the lead buttons are offered only where the host can run them.</summary>
[TestFixture]
public class OverviewCommandsTests
{
    private static IProjectCommands Commands(Action<string, string>? tell = null) =>
        new ProjectCommands(_ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }) { TellCard = tell };

    [Test]
    public void WithNoOverviewDesk_BothButtonsSayTheyAreNotAvailableHere()
    {
        IProjectCommands commands = Commands((_, _) => { });

        Assert.That(new[] { commands.WhyNot(ProjectCommand.MakeOverview), commands.WhyNot(ProjectCommand.AskOverviewProse) },
            Is.All.EqualTo(ProjectCommands.NotHere));
    }
}
