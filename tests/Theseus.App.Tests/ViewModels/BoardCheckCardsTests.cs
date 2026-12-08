using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A step's Review and Tests cards are made whatever the board shows: under the archived view, or with a refresh deferred
/// behind another, a card just written is not on screen, and that must not stop the step's checks.
/// </summary>
[TestFixture]
public class BoardCheckCardsTests
{
    private static readonly CheckStepFacts Step = new("builder", "Login", "login", @"C:\home\work\login", "main", string.Empty,
        DateTimeOffset.UnixEpoch);

    [Test]
    public void ACheckCard_WrittenWhileTheBoardShowsArchivedCards_IsMadeAndSaved()
    {
        BoardFixture fixture = new BoardFixture().With("builder", column: "In progress", area: "Dev");
        fixture.Board.Refresh();
        fixture.Board.ShowArchived = true;

        string key = Cards(fixture, fixture.Board.Refresh).CardFor(Step, WorkstreamRole.Reviewer, []);

        Assert.That(fixture.Sidecars.Single(sidecar => sidecar.Key == key),
            Has.Property(nameof(WorkstreamSidecar.Role)).EqualTo(WorkstreamRole.Reviewer)
                .And.Property(nameof(WorkstreamSidecar.ChecksFor)).EqualTo("builder")
                .And.Property(nameof(WorkstreamSidecar.Column)).EqualTo("In progress"));
    }

    [Test]
    public void ACheckCard_WrittenWhileARefreshIsDeferred_IsMadeAndSaved()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();

        string key = Cards(fixture, refresh: () => { }).CardFor(Step, WorkstreamRole.Tester, []);

        Assert.That(fixture.Sidecars.Single(sidecar => sidecar.Key == key).ChecksFor, Is.EqualTo("builder"));
    }

    [Test]
    public void ACheckCard_AskedForTwiceWhileARefreshIsDeferred_IsMadeOnce()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();
        BoardCheckCards cards = Cards(fixture, refresh: () => { });

        string first = cards.CardFor(Step, WorkstreamRole.Tester, []);

        Assert.That(cards.CardFor(Step, WorkstreamRole.Tester, []), Is.EqualTo(first));
    }

    [Test]
    public void AStepsCheckCard_IsMadeOnce_EvenWhenTheBoardDoesNotShowIt()
    {
        BoardFixture fixture = new BoardFixture().With("builder");
        fixture.Board.Refresh();
        BoardCheckCards cards = Cards(fixture, fixture.Board.Refresh);
        string first = cards.CardFor(Step, WorkstreamRole.Reviewer, []);
        fixture.Board.ShowArchived = true;

        Assert.That(cards.CardFor(Step, WorkstreamRole.Reviewer, []), Is.EqualTo(first));
    }

    private static BoardCheckCards Cards(BoardFixture fixture, Action refresh) =>
        new(fixture.Board, fixture.Plans, () => [], refresh, _ => false, _ => { }, (_, _, _) => { }, (_, _) => { },
            () => DateTimeOffset.UnixEpoch);
}
