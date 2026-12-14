using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Sessions;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Stopping;

[TestFixture]
public class StopRequestTests
{
    private static readonly StopTarget Target =
        new("Robocop to Nexus", @"C:\dev\tfsgit\HANDOFF-nexus.md");

    [Test]
    public void For_NamesTheFileTheSessionShouldWrite()
    {
        Assert.That(StopRequest.For(null, Target), Does.Contain(Target.HandoffPath));
    }

    [Test]
    public void For_AsksForAHandoffBeforeAnExit()
    {
        var request = StopRequest.For(null, Target);

        Assert.That(request.IndexOf("handoff", StringComparison.OrdinalIgnoreCase),
            Is.LessThan(request.IndexOf("exit", StringComparison.OrdinalIgnoreCase)),
            "a session that exits first writes nothing, which is the whole value of stopping");
    }

    [Test]
    public void For_UsesTheConfiguredWordingWhenThereIsSome()
    {
        var request = StopRequest.For("Down tools. Notes to " + StopRequest.HandoffPlaceholder + ".", Target);

        Assert.That(request, Is.EqualTo($@"Down tools. Notes to {Target.HandoffPath}."));
    }

    [Test]
    public void For_LeavesNoPlaceholderUnfilled()
    {
        Assert.That(StopRequest.For(null, Target), Does.Not.Contain(StopRequest.HandoffPlaceholder));
    }

    [Test]
    public void For_IgnoresWordingThatIsNothingButSpace()
    {
        Assert.That(StopRequest.For("   ", Target), Is.EqualTo(StopRequest.For(null, Target)));
    }

    [Test]
    public void For_NamesTheFileWhenTheConfiguredWordingDoesNot()
    {
        string request = StopRequest.For("Down tools and exit.", Target);

        Assert.That(request, Is.EqualTo($"Down tools and exit.{Environment.NewLine}{Environment.NewLine}{StopRequest.HandoffLinePrefix}{Target.HandoffPath}"));
    }

    [Test]
    public void StopMessage_DeliveredToASessionWhoseCardHasNoSettledNotesNamesTheFileTheBoardProposes()
    {
        const string session = "6d6d6d6d-1111-4222-8333-444455556666";
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-stop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            Workstream card = new("sample-card", "Sample card", "#208DD7", false, directory, [], "Begin the work.", 0, "Doing",
                false, false, false, session, [], null, DateTimeOffset.UtcNow);
            LiveSession live = new(4242, session, directory, "Sample card", "busy", "cli", DateTimeOffset.UtcNow);
            StopTarget target = StopSelection.ForWorkstream(card, new SessionRegistrySnapshot([live], 0, 0),
                new Dictionary<string, string> { [session] = "Sample card" }).Single();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            PendingStopRequest request = new(session, card.Key, card.Title, StopRequest.For("Down tools and exit.", target), now, now.AddMinutes(10))
            {
                HandoffPath = target.HandoffPath,
            };

            SessionMessage message = StopMessage.From(request, "stop-1", detailPath: null);

            Assert.That(message.Text, Does.Contain(Path.Combine(directory, "HANDOFF-sample-card.md")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public void For_AddressesTheSessionDirectlyRatherThanTalkingAboutIt()
    {
        Assert.That(StopRequest.For(null, Target), Does.Not.Contain(Target.SessionName),
            "the request is pasted into that session's own prompt, so naming it would be odd");
    }
}
