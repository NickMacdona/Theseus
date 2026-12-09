using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Tests.Events;
using static Theseus.Tests.Links.LinkFixture;

namespace Theseus.Tests.Links;

[TestFixture]
public class LinkBadgesTests
{
    private LinkFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new LinkFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task For_ACardWithOpenBlockersSaysHowManyAndTheBlockingCardHowManyItBlocks()
    {
        await _fixture.LinkAsync(W, CardBlocker(B));
        await _fixture.LinkAsync(C, CardBlocker(B));
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));

        CardLinkBadges onW = await BadgesAsync(W);
        CardLinkBadges onB = await BadgesAsync(B);

        Assert.Multiple(() =>
        {
            Assert.That(onW.Blocked!.Text, Is.EqualTo("blocked by 2"));
            Assert.That(onW.Blocked.Abandoned, Is.False);
            Assert.That((onW.Ready, onW.Blocks), Is.EqualTo(((ReadyBadge?)null, (BlocksBadge?)null)));
            Assert.That(onB.Blocks!.Text, Is.EqualTo("blocks 2"));
            Assert.That(onB.Blocked, Is.Null);
        });
    }

    [Test]
    public async Task For_ACardWatchingABlockingPullRequestCountsItAsABlocker()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));

        Assert.That((await BadgesAsync(B)).Blocks!.Text, Is.EqualTo("blocks 1"));
    }

    [Test]
    public async Task For_ACardWhoseBlockerWasAbandonedShowsItDistinctly()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Pr.State(PullRequestStatus.Abandoned, minute: 1));

        BlockedByBadge badge = (await BadgesAsync(W)).Blocked!;

        Assert.That((badge.Abandoned, badge.Text), Is.EqualTo((true, "blocked by 1, blocker abandoned")));
    }

    [Test]
    public async Task For_ACardWhoseLastBlockerClearedIsReadyUntilASessionIsHandedTheNews()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Merged());

        CardLinkBadges before = await BadgesAsync(W);
        _fixture.Mailbox.Claim(W, SessionW, HookEvents.UserPromptSubmit, Pr.T0.AddMinutes(5));
        CardLinkBadges after = await BadgesAsync(W);

        Assert.That(before.Ready!.Text, Is.EqualTo("ready"));
        Assert.That(before.Blocked, Is.Null);
        Assert.That(after, Is.EqualTo(CardLinkBadges.None));
    }

    [Test]
    public async Task For_ACardWithAnotherOpenBlockerIsNotReady()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.LinkAsync(W, CardBlocker(B));
        await _fixture.Feed.PlayAsync(Merged());

        CardLinkBadges badges = await BadgesAsync(W);

        Assert.That(badges.Ready, Is.Null);
        Assert.That(badges.Blocked!.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task For_AnUnchangedCardGivesEqualBadgesSoTheCardIsNotRedrawn()
    {
        await _fixture.LinkAsync(W, CardBlocker(B));

        CardLinkBadges firstW = await BadgesAsync(W);
        CardLinkBadges firstB = await BadgesAsync(B);

        Assert.That(await BadgesAsync(W), Is.EqualTo(firstW).And.Not.SameAs(firstW));
        Assert.That(await BadgesAsync(B), Is.EqualTo(firstB).And.Not.SameAs(firstB));
    }

    private async Task<CardLinkBadges> BadgesAsync(string card) =>
        LinkBadges.For(await _fixture.Book.SnapshotAsync(CancellationToken.None), card,
            _fixture.Mailbox.Pending(card).Select(message => message.Id).ToHashSet());
}
