using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

[TestFixture]
public class BoardAxisTests
{
    private static readonly string[] Lanes = ["Today", "In flight", "Parked", "Done"];

    [Test]
    public void Resolve_KeepsACardInTheLaneItRecords()
    {
        Assert.That(BoardAxis.Stages.Resolve("Parked", Lanes), Is.EqualTo("Parked"));
    }

    [Test]
    public void Resolve_ReadsALaneWrittenBeforeLanesHadNames()
    {
        Assert.That(BoardAxis.Stages.Resolve("InFlight", Lanes), Is.EqualTo("In flight"),
            "boards written when the lanes were an enum must not lose their cards");
    }

    [Test]
    public void Resolve_IgnoresCaseAndPunctuationSoRenamingALaneDoesNotEmptyIt()
    {
        Assert.That(BoardAxis.Stages.Resolve("in-flight", Lanes), Is.EqualTo("In flight"));
        Assert.That(BoardAxis.Stages.Resolve("IN FLIGHT", Lanes), Is.EqualTo("In flight"));
    }

    [Test]
    public void Resolve_PutsACardWhoseLaneWasDeletedInTheFirstLaneRatherThanNowhere()
    {
        Assert.That(BoardAxis.Stages.Resolve("Blocked", Lanes), Is.EqualTo("Today"));
    }

    [Test]
    public void Resolve_PlacesACardThatHasNeverBeenInALane()
    {
        Assert.That(BoardAxis.Stages.Resolve(null, Lanes), Is.EqualTo("Today"));
        Assert.That(BoardAxis.Stages.Resolve(string.Empty, Lanes), Is.EqualTo("Today"));
    }

    [Test]
    public void Sanitise_DropsTheBlankLinesLeftBehindWhileTyping()
    {
        Assert.That(BoardAxis.Stages.Sanitise(["Today", "   ", "Done"]), Is.EqualTo(new[] { "Today", "Done" }));
    }

    [Test]
    public void Sanitise_TrimsLaneNames()
    {
        Assert.That(BoardAxis.Stages.Sanitise(["  Today  "]), Is.EqualTo(new[] { "Today" }));
    }

    [Test]
    public void Sanitise_RefusesTwoLanesThatWouldBeIndistinguishable()
    {
        Assert.That(BoardAxis.Stages.Sanitise(["In flight", "in-flight"]), Is.EqualTo(new[] { "In flight" }),
            "cards resolve by loose name, so two lanes matching loosely would compete for the same cards");
    }

    [Test]
    public void Sanitise_KeepsTheOrderTheLanesWereGivenIn()
    {
        Assert.That(BoardAxis.Stages.Sanitise(["Done", "Today"]), Is.EqualTo(new[] { "Done", "Today" }));
    }

    [Test]
    public void Sanitise_FallsBackToTheDefaultsRatherThanLeavingABoardWithNowhereToPutACard()
    {
        Assert.That(BoardAxis.Stages.Sanitise([]), Is.EqualTo(BoardAxis.Stages.Default));
        Assert.That(BoardAxis.Stages.Sanitise(null), Is.EqualTo(BoardAxis.Stages.Default));
        Assert.That(BoardAxis.Stages.Sanitise(["  "]), Is.EqualTo(BoardAxis.Stages.Default));
    }

    [Test]
    public void Sanitise_AllowsAsManyLanesAsAreWanted()
    {
        List<string> many = Enumerable.Range(1, 9).Select(number => $"Lane {number}").ToList();

        Assert.That(BoardAxis.Stages.Sanitise(many), Is.EqualTo(many));
    }

    [Test]
    public void Resolve_CopesWithABoardConfiguredWithNoLanes()
    {
        Assert.That(BoardAxis.Stages.Resolve("Today", []), Is.EqualTo(BoardAxis.Stages.Default[0]));
    }

    [Test]
    public void Areas_ResolveLikeStages_AndFallBackToUnfiled()
    {
        Assert.Multiple(() =>
        {
            Assert.That(BoardAxis.Areas.Resolve("support & admin", ["Dev", "Support & Admin"]), Is.EqualTo("Support & Admin"));
            Assert.That(BoardAxis.Areas.Resolve("Dev", []), Is.EqualTo(BoardAxis.Unfiled));
            Assert.That(BoardAxis.Areas.Sanitise([" ", ""]), Is.EqualTo(new[] { BoardAxis.Unfiled }));
        });
    }
}
