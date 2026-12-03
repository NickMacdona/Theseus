using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Model.Sessions;

namespace Theseus.Tests.Launching;

/// <summary>
/// Spotting a workstream whose tab is still open with nothing running in it.
///
/// The real case, 2026-09-07: sessions left in their tabs over a weekend, their Claude processes
/// gone by Monday, and Start resumed three of them into second tabs beside the first. Nothing was
/// registered for them, so every check Theseus had said go — but the tab was there to be seen.
/// </summary>
[TestFixture]
public class AbandonedTabsTests
{
    private const string SessionId = "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa";

    [Test]
    public void Among_FindsAWorkstreamWhoseTabOutlivedItsSession()
    {
        Workstream stopping = Workstream("ledger-mcp", "MCP: LEDGER Changes");

        Assert.That(
            AbandonedTabs.Among([stopping], ["MCP: LEDGER Changes", "TailHawk"], SessionRegistrySnapshot.Empty)
                .Select(w => w.Key),
            Is.EqualTo(new[] { "ledger-mcp" }));
    }

    [Test]
    public void Among_IgnoresAWorkstreamWithNoTabOfItsOwn()
    {
        Assert.That(
            AbandonedTabs.Among([Workstream("dev", "Job queue")], ["TailHawk"], SessionRegistrySnapshot.Empty),
            Is.Empty);
    }

    [Test]
    public void Among_IgnoresAWorkstreamWhoseSessionIsActuallyRunning()
    {
        Workstream running = Workstream("tailhawk", "TailHawk") with { LastSessionId = SessionId };

        Assert.That(
            AbandonedTabs.Among([running], ["TailHawk"], Live(SessionId)), Is.Empty,
            "a live session's tab is doing its job; a Start already refuses that workstream");
    }

    [Test]
    public void Among_MatchesTheNameLooselyBecauseATitleIsTypedByAPerson()
    {
        Workstream workstream = Workstream("ledger", "MCP: LEDGER Changes");

        Assert.That(
            AbandonedTabs.Among([workstream], ["mcp ledger changes"], SessionRegistrySnapshot.Empty),
            Has.Count.EqualTo(1),
            "punctuation and case must not decide whether a second tab is opened");
    }

    [Test]
    public void Among_FindsNothingWhenNoTabCouldBeRead()
    {
        // Every terminal elevated, or none open. The guard is best-effort and says so by finding
        // nothing rather than by guessing.
        Assert.That(
            AbandonedTabs.Among([Workstream("ledger", "MCP: LEDGER Changes")], [], SessionRegistrySnapshot.Empty),
            Is.Empty);
    }

    [Test]
    public void Among_KeepsTheOrderItWasGiven()
    {
        Workstream first = Workstream("one", "First");
        Workstream second = Workstream("two", "Second");

        Assert.That(
            AbandonedTabs.Among([first, second], ["Second", "First"], SessionRegistrySnapshot.Empty)
                .Select(w => w.Key),
            Is.EqualTo(new[] { "one", "two" }));
    }

    [Test]
    public void Among_LeavesATabToTheSiblingOfTheSameNameThatIsLaunchingOrRunning()
    {
        // Two checks of the same work share a title. Pressing Start on the second while the first's tab was opening
        // held it as "already has a tab open", and every verifier Start asked for Open new tabs.
        Workstream second = Workstream("verify-two", "Verify: Search");

        Assert.That(
            AbandonedTabs.Among([second], ["Verify: Search"], SessionRegistrySnapshot.Empty, occupiedTitles: ["Verify: Search"]),
            Is.Empty);
    }

    [Test]
    public void Among_StillFindsATabTheSiblingsDoNotAccountFor()
    {
        Workstream second = Workstream("verify-two", "Verify: Search");

        Assert.That(
            AbandonedTabs.Among([second], ["Verify: Search", "Verify: Search"], SessionRegistrySnapshot.Empty,
                occupiedTitles: ["Verify: Search"]).Select(w => w.Key),
            Is.EqualTo(new[] { "verify-two" }),
            "two tabs and one sibling running: the other tab is still nobody's");
    }

    [Test]
    public void Among_RefusesNothingRatherThanThrowing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => AbandonedTabs.Among(null!, [], SessionRegistrySnapshot.Empty), Throws.ArgumentNullException);
            Assert.That(() => AbandonedTabs.Among([], null!, SessionRegistrySnapshot.Empty), Throws.ArgumentNullException);
            Assert.That(() => AbandonedTabs.Among([], [], null!), Throws.ArgumentNullException);
        });
    }

    private static SessionRegistrySnapshot Live(string sessionId) =>
        new([new LiveSession(4242, sessionId, @"C:\work\repo", "name", "busy", "cli", DateTimeOffset.UtcNow)], 0, 0);

    private static Workstream Workstream(string key, string title) =>
        new(key, title, "#208DD7", ColorIsManual: true, @"C:\work\repo", [], "Carry on.", 1,
            "New", IsBlocked: false, ReopenTomorrow: true, IsArchived: false, LastSessionId: null,
            [], null, DateTimeOffset.UtcNow);
}
