using Theseus.Model.Duties;

namespace Theseus.Tests.Duties;

/// <summary>The queue says why it passes over a card once, when the reason changes, not at every look.</summary>
[TestFixture]
public class QueueReasonsTests
{
    [Test]
    public void AReason_IsSaidOnce_ThenAgainOnlyWhenItChanges()
    {
        var reasons = new QueueReasons();

        var first = reasons.Changed([("card", "it has not been idle long enough")]);
        var same = reasons.Changed([("card", "it has not been idle long enough")]);
        var moved = reasons.Changed([("card", null)]);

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
        var reasons = new QueueReasons();
        reasons.Changed([("card", "it is paused")]);
        reasons.Changed([]);

        Assert.That(reasons.Changed([("card", "it is paused")]), Has.Count.EqualTo(1));
    }
}
