using Theseus.Infrastructure.Persistence.Migrations;
using Theseus.Model.Domain;
using Theseus.Model.Settings;

namespace Theseus.Tests.Persistence;

/// <summary>The one-off tidy of the grid agreed, run against the board as it was that day.</summary>
[TestFixture]
public class BoardTidyTests
{
    private static readonly DateTimeOffset Nine = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    private static TheseusSettings Before() => TheseusSettings.Default with
    {
        Lanes = ["New", "Planning", "In progress", "Testing", "Paused", "Done"],
        Areas = ["Admin Tasks", "Research", "Spikes", "Dev", "Support", "Side Project"],
        CollapsedAreas = ["Research"],
    };

    [Test]
    public void Apply_DropsPausedRenamesTestingAndMergesTheSparseRows()
    {
        (TheseusSettings? settings, IReadOnlyList<WorkstreamSidecar> _) = new BoardTidy().Apply(Before(), []);

        Assert.Multiple(() =>
        {
            Assert.That(settings.Lanes, Is.EqualTo(new[] { "New", "Planning", "In progress", "Review", "Done" }));
            Assert.That(settings.Areas, Is.EqualTo(new[] { "Support & admin", "Research & spikes", "Dev", "Side projects" }));
            Assert.That(settings.CollapsedAreas, Is.EqualTo(new[] { "Research & spikes" }));
            Assert.That(settings.CollapsedStages, Does.Contain("Done"), "Done starts folded");
            Assert.That(settings.BoardRevision, Is.EqualTo(BoardTidy.Revision));
            Assert.That(new BoardTidy().IsNeeded(settings), Is.False, "it runs once");
        });
    }

    [Test]
    public void Apply_MarksPausedCardsAndPutsThemWhereTheyCanBeStartedFrom()
    {
        (TheseusSettings _, IReadOnlyList<WorkstreamSidecar>? sidecars) = new BoardTidy().Apply(Before(),
        [
            Sidecar("ran-before", "Paused", "Dev", "session-1"),
            Sidecar("never-ran", "Paused", "Spikes", null),
            Sidecar("testing", "Testing", "Support", "session-2"),
            Sidecar("busy", "In progress", "Research", "session-3"),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(Place(sidecars, "ran-before"), Is.EqualTo(("In progress", "Dev", true)));
            Assert.That(Place(sidecars, "never-ran"), Is.EqualTo(("New", "Research & spikes", true)));
            Assert.That(Place(sidecars, "testing"), Is.EqualTo(("Review", "Support & admin", false)));
            Assert.That(Place(sidecars, "busy"), Is.EqualTo(("In progress", "Research & spikes", false)));
        });
    }

    [Test]
    public void IsNeeded_OnlyForABoardNotYetTidied()
    {
        Assert.That(new BoardTidy().IsNeeded(Before()), Is.True);
        Assert.That(new BoardTidy().IsNeeded(Before() with { BoardRevision = BoardTidy.Revision }), Is.False);
    }

    [Test]
    public void Apply_KeepsEachRenamedAreaInTheWindowItsSessionsAlreadyHave()
    {
        (TheseusSettings? settings, IReadOnlyList<WorkstreamSidecar> _) = new BoardTidy().Apply(Before(), []);

        Assert.That(settings.AreaWindows, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["Research & spikes"] = "research",
            ["Support & admin"] = "admin-tasks",
            ["Side projects"] = "side-project",
        }), "a renamed area otherwise opens a new window beside the one its tabs are in (2026-11-02)");
    }

    [Test]
    public void Apply_ToABoardAlreadyTidiedOnlyAddsTheWindows_LeavingItsGridAlone()
    {
        (TheseusSettings? tidied, IReadOnlyList<WorkstreamSidecar> _) = new BoardTidy().Apply(Before(), []);
        TheseusSettings regrown = tidied with { BoardRevision = 2, Lanes = [.. tidied.Lanes, "Paused"], AreaWindows = new Dictionary<string, string>() };
        WorkstreamSidecar[] sidecars = new[] { Sidecar("a", "Paused", "Side projects", lastSession: null) };

        (TheseusSettings? settings, IReadOnlyList<WorkstreamSidecar>? cards) = new BoardTidy().Apply(regrown, sidecars);

        Assert.Multiple(() =>
        {
            Assert.That(settings.Lanes, Does.Contain("Paused"), "a column added back after the tidy stays");
            Assert.That(cards, Is.EqualTo(sidecars));
            Assert.That(settings.AreaWindows["Side projects"], Is.EqualTo("side-project"));
            Assert.That(settings.BoardRevision, Is.EqualTo(BoardTidy.Revision));
        });
    }

    private static (string Column, string? Area, bool IsPaused) Place(IReadOnlyList<WorkstreamSidecar> sidecars, string key) =>
        sidecars.Single(sidecar => sidecar.Key == key) is var found ? (found.Column, found.Area, found.IsPaused) : default;

    private static WorkstreamSidecar Sidecar(string key, string column, string area, string? lastSession) =>
        new(key, column, IsBlocked: false, IsArchived: false, ColorIsManual: false, ReopenTomorrow: true, [], null,
            lastSession, Nine, Nine) { Area = area };
}
