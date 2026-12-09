using System.Text.Json.Nodes;
using Theseus.Core.Locks;
using Theseus.Core.Mcp;

namespace Theseus.Tests.Locks;

[TestFixture]
public class LockToolsTests
{
    private static readonly McpSession SessionA = new("session-a", "card-a", "Card A");
    private static readonly McpSession SessionB = new("session-b", "card-b", "Card B");

    private LockBed _bed = null!;
    private IReadOnlyList<IMcpTool> _tools = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new LockBed();
        _tools = LockTools.Create(_bed.Service, _bed.Clock, TimeZoneInfo.Utc);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void Tools_AreClaimReleaseAndStatusWithTheLockNamesInTheirSchema()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_tools.Select(tool => tool.Name), Is.EqualTo(new[] { "claim_lock", "release_lock", "lock_status" }));
            Assert.That((string?)_tools[0].Descriptor["inputSchema"]!["properties"]!["name"]!["description"],
                Does.EndWith("The locks are: sample-stack, sample-printer."));
            Assert.That(_tools[0].Descriptor["inputSchema"]!["required"]!.AsArray().Select(node => (string?)node), Is.EqualTo(new[] { "name" }));
        });
    }

    [Test]
    public async Task ClaimLock_SaysTheCardHoldsItNow()
    {
        (string text, bool error) = await CallAsync("claim_lock", SessionA, LockBed.Stack);

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((text, error), Is.EqualTo(("Lock sample-stack is now held by this card.", false)));
            Assert.That((await _bed.StateAsync()).Holder, Is.EqualTo(new LockHolder("card-a", "Card A", "session-a", _bed.Clock.UtcNow)));
        });
    }

    [Test]
    public async Task ClaimLock_OfAHeldLockNamesTheHolderAndThePlaceInTheWaitingList()
    {
        await CallAsync("claim_lock", SessionA, LockBed.Stack);

        (string text, bool error) = await CallAsync("claim_lock", SessionB, LockBed.Stack);

        Assert.That((text, error), Is.EqualTo((
            "Lock sample-stack is held by card \"Card A\" (card-a) since 09:00; this card is number 1 in the waiting list.", false)));
    }

    [Test]
    public async Task ClaimLock_OfAnUnknownLockIsAnErrorListingTheKnownNames()
    {
        (string text, bool error) = await CallAsync("claim_lock", SessionA, "nope");

        Assert.That((text, error), Is.EqualTo(("There is no lock named \"nope\". The locks are: sample-stack, sample-printer.", true)));
    }

    [Test]
    public async Task ReleaseLock_ByAnotherCardIsAnError()
    {
        await CallAsync("claim_lock", SessionA, LockBed.Stack);

        (string text, bool error) = await CallAsync("release_lock", SessionB, LockBed.Stack);

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.True);
            Assert.That(text, Does.StartWith("Lock sample-stack is held by card \"Card A\" (card-a), not by this card"));
        });
    }

    [Test]
    public async Task ReleaseLock_ByTheHolderReleasesIt()
    {
        await CallAsync("claim_lock", SessionA, LockBed.Stack);

        (string text, bool error) = await CallAsync("release_lock", SessionA, LockBed.Stack);

        Assert.That((text, error), Is.EqualTo(("Lock sample-stack is released and is free.", false)));
    }

    [Test]
    public async Task LockStatus_ListsEveryLockWithItsHolderAndWaitingList()
    {
        await CallAsync("claim_lock", SessionA, LockBed.Stack);
        await CallAsync("claim_lock", SessionB, LockBed.Stack);

        (string text, bool error) = await CallAsync("lock_status", SessionB, null);
        JsonArray locks = JsonNode.Parse(text)!["locks"]!.AsArray();
        JsonObject stack = locks[0]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.False);
            Assert.That(locks.Select(entry => ((string?)entry!["name"], (string?)entry["state"])),
                Is.EqualTo(new[] { ((string?)"sample-stack", (string?)"held"), ("sample-printer", "free") }));
            Assert.That(((string?)stack["holder"]!["card"], (string?)stack["holder"]!["title"], (string?)stack["holder"]!["since"]),
                Is.EqualTo(("card-a", "Card A", "09:00")));
            Assert.That((bool?)stack["heldByThisCard"], Is.False);
            Assert.That(stack["waiting"]!.AsArray().Select(entry => ((int?)entry!["position"], (string?)entry["card"])),
                Is.EqualTo(new[] { ((int?)1, (string?)"card-b") }));
            Assert.That(locks[1]!["holder"], Is.Null);
        });
    }

    [Test]
    public async Task LockStatus_WithANameListsOnlyThatLock()
    {
        (string text, bool _) = await CallAsync("lock_status", SessionA, LockBed.Printer);

        Assert.That(JsonNode.Parse(text)!["locks"]!.AsArray().Select(entry => (string?)entry!["name"]), Is.EqualTo(new[] { "sample-printer" }));
    }

    [Test]
    public async Task LockStatus_OfAnUnknownLockIsAnError()
    {
        (string text, bool error) = await CallAsync("lock_status", SessionA, "nope");

        Assert.That((text, error), Is.EqualTo(("There is no lock named \"nope\". The locks are: sample-stack, sample-printer.", true)));
    }

    private async Task<(string Text, bool IsError)> CallAsync(string tool, McpSession session, string? name)
    {
        JsonObject arguments = name is null ? [] : new JsonObject { ["name"] = name };
        JsonObject result = await _tools.Single(candidate => candidate.Name == tool).CallAsync(session, arguments, CancellationToken.None);

        return ((string)result["content"]![0]!["text"]!, (bool)result["isError"]!);
    }
}
