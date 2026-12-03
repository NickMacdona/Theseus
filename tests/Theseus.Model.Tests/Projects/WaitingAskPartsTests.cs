using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// An ask's question, its options and when it is asked for, read from the words after its whom (1.6b, Nigel 2026-11-27:
/// "I and my colleagues really have no idea what is being asked here").
/// </summary>
[TestFixture]
public class WaitingAskPartsTests
{
    [Test]
    public void AnAskWithOptions_HasItsQuestionAndEachOption()
    {
        WaitingAsk ask = CriterionWaiting.Parse("Waiting: owner: Which night can it run? [Tonight | Tomorrow night]")!.Asks.Single();

        Assert.That((ask.Question, ask.Options, ask.FromPhase), Is.EqualTo(("Which night can it run?", new[] { "Tonight", "Tomorrow night" }, (int?)null)));
    }

    [Test]
    public void AnAskForALaterPhase_SaysWhich_AndKeepsItsOptions()
    {
        WaitingAsk ask = CriterionWaiting.Parse("Waiting: owner: When should it start? [Now | Later] (from phase 5)")!.Asks.Single();

        Assert.That((ask.Question, ask.Options.Count, ask.FromPhase), Is.EqualTo(("When should it start?", 2, (int?)5)));
    }

    [Test]
    public void AnOlderAsk_IsItsOwnQuestion_WithNoOptions()
    {
        WaitingAsk ask = CriterionWaiting.Parse("Waiting: owner: a night to run it")!.Asks.Single();

        Assert.That((ask.Question, ask.Options, ask.FromPhase), Is.EqualTo(("a night to run it", Array.Empty<string>(), (int?)null)));
    }

    [Test]
    public void ASemicolonInAQuestionWithOptions_DoesNotSplitTheNote()
    {
        CriterionWaiting waiting = CriterionWaiting.Parse("Waiting: owner: Which; and why? [A | B]; work: the store")!;

        Assert.That(waiting.Asks.Select(ask => ask.Question), Is.EqualTo(new[] { "Which; and why?", "the store" }));
    }

    [Test]
    public void TheWordsWritten_ArePutTogetherAsTheFileReadsThem()
    {
        Assert.That(WaitingAsk.Words("Which night?", ["Tonight", "Tomorrow"], 3), Is.EqualTo("Which night? [Tonight | Tomorrow] (from phase 3)"));
        Assert.That(new WaitingAsk(true, WaitingAsk.Words("Which?", ["A"], null)).Options, Is.EqualTo(new[] { "A" }));
    }

    [Test]
    public void AskingLater_KeepsTheQuestionAndOptions_AndMarksThePhase()
    {
        WaitingAsk ask = new WaitingAsk(true, "Which? [A | B]");

        Assert.That(ask.Later(4).What, Is.EqualTo("Which? [A | B] (from phase 4)"));
        Assert.That(ask.Later(4).Later(5).What, Is.EqualTo("Which? [A | B] (from phase 5)"), "one mark, the latest");
    }

    [Test]
    public void AQuestionWithAColon_StaysTheOwners_SinceItCarriesItsOptions()
    {
        WaitingAsk ask = CriterionWaiting.Parse("Waiting: owner: Merge strategy: squash or rebase? [Squash | Rebase]")!.Asks.Single();

        Assert.That(ask.Who([]), Is.Null, "review of 1.6b, finding 1: it was read as waiting on \"Merge strategy\"");
        Assert.That(ask.Question, Is.EqualTo("Merge strategy: squash or rebase?"));
    }
}
