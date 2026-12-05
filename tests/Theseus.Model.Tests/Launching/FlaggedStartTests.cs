using Theseus.Model.Domain;
using Theseus.Model.Launching;

namespace Theseus.Tests.Launching;

/// <summary>Starting a paused or blocked workstream asks first whether the mark still holds.</summary>
[TestFixture]
public class FlaggedStartTests
{
    private static readonly DateTimeOffset Nine = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void Among_FindsOnlyTheMarkedOnes()
    {
        IReadOnlyList<Workstream> marked = FlaggedStart.Among([Card("plain"), Card("paused", paused: true), Card("blocked", blocked: true)]);

        Assert.That(marked.Select(workstream => workstream.Key), Is.EqualTo(new[] { "paused", "blocked" }));
    }

    [Test]
    public void Question_NamesEachMarkAndHowManyOfTheCardsStartingAreMarked()
    {
        string question = FlaggedStart.Question([Card("auth", paused: true, blocked: true)], others: 2);

        Assert.Multiple(() =>
        {
            Assert.That(question, Does.StartWith("1 of the 3 cards you are starting is marked paused or blocked:"));
            Assert.That(question, Does.Contain("Auth is marked paused and blocked."));
            Assert.That(question, Does.Not.Contain("Yes").And.Not.Contain("No "), "the buttons say what they do (baseline A3)");
        });
    }

    [Test]
    public void Question_WhenNothingElseIsStarting()
    {
        string question = FlaggedStart.Question([Card("auth", paused: true), Card("cache", blocked: true)], others: 0);

        Assert.That(question, Does.StartWith("The 2 cards you are starting are marked paused or blocked:"));
        Assert.That(question, Does.Contain("Cache is marked blocked."));
    }

    [Test]
    public void Cleared_TakesBothMarksOff()
    {
        Workstream cleared = FlaggedStart.Cleared(Card("auth", paused: true, blocked: true));

        Assert.That((cleared.IsPaused, cleared.IsBlocked), Is.EqualTo((false, false)));
    }

    private static Workstream Card(string key, bool paused = false, bool blocked = false) =>
        new Workstream(key, char.ToUpperInvariant(key[0]) + key[1..], "#208DD7", false, @"C:\work", [], "Carry on.", 0, "New",
            blocked, false, false, null, [], null, Nine)
        .WithHold(paused ? CardHold.ByOwner : null);
}
