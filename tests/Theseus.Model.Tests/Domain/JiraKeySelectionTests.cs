using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

[TestFixture]
public class JiraKeySelectionTests
{
    [Test]
    public void Visible_ShowsAnIssueTheSessionRaisedAfterTheWorkstreamWasCreated()
    {
        IReadOnlyList<string> keys = JiraKeySelection.Visible(["KITE-742"], "Look at the support case.", null, null);

        Assert.That(keys, Is.EqualTo(new[] { "KITE-742" }),
            "the prompt was written before the issue existed, so nothing else can know about it");
    }

    [Test]
    public void Visible_CombinesThePromptTheSessionAndTheBoardRatherThanRankingThem()
    {
        IReadOnlyList<string> keys = JiraKeySelection.Visible(["KITE-742"], "Continue MOTH-101.", ["KITE-9"], null);

        Assert.That(keys, Is.EquivalentTo(new[] { "MOTH-101", "KITE-742", "KITE-9" }));
    }

    [Test]
    public void Visible_KeepsAKeyOffTheCardOnceItHasBeenTakenOff()
    {
        IReadOnlyList<string> keys = JiraKeySelection.Visible(["KITE-742"], "Continue MOTH-101.", null, ["KITE-742"]);

        Assert.That(keys, Is.EqualTo(new[] { "MOTH-101" }),
            "the session goes on naming it, so without a record of the removal it would come back");
    }

    [Test]
    public void Visible_SaysEachKeyOnceHoweverManyPlacesNameIt()
    {
        IReadOnlyList<string> keys = JiraKeySelection.Visible(["MOTH-101"], "Continue MOTH-101.", ["MOTH-101"], null);

        Assert.That(keys, Has.Count.EqualTo(1));
    }

    [Test]
    public void Visible_CopesWithAWorkstreamNobodyHasSaidAnythingAbout()
    {
        Assert.That(JiraKeySelection.Visible(null, null, null, null), Is.Empty);
    }

    [Test]
    public void Removed_RemembersWhatWasTakenOffTheCard()
    {
        IReadOnlyList<string> removed = JiraKeySelection.Removed(["MOTH-101", "KITE-742"], ["MOTH-101"], null);

        Assert.That(removed, Is.EqualTo(new[] { "KITE-742" }));
    }

    [Test]
    public void Removed_ForgetsAKeyThatHasBeenPutBack()
    {
        IReadOnlyList<string> removed = JiraKeySelection.Removed(["MOTH-101"], ["MOTH-101", "KITE-742"], ["KITE-742"]);

        Assert.That(removed, Is.Empty,
            "adding a key by hand undoes having taken it away, without anybody needing to know that");
    }

    [Test]
    public void Removed_KeepsWhatWasAlreadyDismissed()
    {
        IReadOnlyList<string> removed = JiraKeySelection.Removed(["MOTH-101"], ["MOTH-101"], ["KITE-742"]);

        Assert.That(removed, Is.EqualTo(new[] { "KITE-742" }));
    }
}
