using Theseus.Model.Duties;

namespace Theseus.Tests.Duties;

/// <summary>The queue says why it passes over a card once, when the reason changes, not at every look.</summary>
[TestFixture]
public class QueueReasonsTests
{
    [Test]
    public void AReason_IsSaidOnce_ThenAgainOnlyWhenItChanges()
    {
        QueueReasons reasons = new QueueReasons();

        IReadOnlyList<(string Card, string Reason)> first = reasons.Changed([("card", "it has not been idle long enough")]);
        IReadOnlyList<(string Card, string Reason)> same = reasons.Changed([("card", "it has not been idle long enough")]);
        IReadOnlyList<(string Card, string Reason)> moved = reasons.Changed([("card", null)]);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new[] { ("card", "it has not been idle long enough") }));
            Assert.That(same, Is.Empty);
            Assert.That(moved, Is.EqualTo(new[] { ("card", "resumed") }));
        });
    }

    [Test]
    public void ACardThatLeavesTheQueue_IsSaidAgainWhenItComesBack()
    {
        QueueReasons reasons = new QueueReasons();
        reasons.Changed([("card", "it is paused")]);
        reasons.Changed([]);

        Assert.That(reasons.Changed([("card", "it is paused")]), Has.Count.EqualTo(1));
    }
}
