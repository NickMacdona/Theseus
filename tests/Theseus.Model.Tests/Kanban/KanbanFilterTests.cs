using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.Tests.Kanban;

[TestFixture]
public class KanbanFilterTests
{
    private static readonly (PieceKind Kind, bool Running)[] Cards =
    [
        (PieceKind.Bug, true), (PieceKind.Bug, false), (PieceKind.Bug, false),
        (PieceKind.Build, true), (PieceKind.Spec, false), (PieceKind.Freeform, true),
    ];

    [Test]
    public void ShowAll_ShowsEveryCard()
    {
        Assert.That(Cards.Count(card => KanbanFilter.All.Shows(card.Kind, card.Running)), Is.EqualTo(Cards.Length));
        Assert.That(KanbanFilter.All.IsAll, Is.True);
    }

    [Test]
    public void RunningOnly_ShowsOnlyRunningCards()
    {
        var filter = KanbanFilter.All.WithRunningOnly(true);

        Assert.That(Cards.Where(card => filter.Shows(card.Kind, card.Running)), Is.EquivalentTo(Cards.Where(card => card.Running)));
    }

    [Test]
    public void AKind_ShowsOnlyThatKind()
    {
        var filter = KanbanFilter.All.WithKind(PieceKind.Bug, true);

        Assert.That(Cards.Count(card => filter.Shows(card.Kind, card.Running)), Is.EqualTo(3));
    }

    [Test]
    public void SeveralKinds_ShowEachOfThem()
    {
        var filter = KanbanFilter.All.WithKind(PieceKind.Bug, true).WithKind(PieceKind.Spec, true);

        Assert.That(Cards.Count(card => filter.Shows(card.Kind, card.Running)), Is.EqualTo(4));
    }

    [Test]
    public void RunningOnlyAndAKind_Combine()
    {
        var filter = KanbanFilter.All.WithRunningOnly(true).WithKind(PieceKind.Bug, true);

        Assert.That(Cards.Where(card => filter.Shows(card.Kind, card.Running)), Is.EqualTo(new[] { (PieceKind.Bug, true) }));
    }

    [Test]
    public void TurningEveryKindOff_ShowsEveryKindAgain()
    {
        var filter = KanbanFilter.All.WithKind(PieceKind.Bug, true).WithKind(PieceKind.Bug, false);

        Assert.That(filter.IsAll, Is.True);
    }

    [Test]
    public void AKindsCount_FollowsRunningOnly_AndRunningsCountFollowsTheKinds()
    {
        var running = KanbanFilter.All.WithRunningOnly(true);
        var bugs = KanbanFilter.All.WithKind(PieceKind.Bug, true);

        Assert.Multiple(() =>
        {
            Assert.That(KanbanFilter.All.CountOf(PieceKind.Bug, Cards), Is.EqualTo(3));
            Assert.That(running.CountOf(PieceKind.Bug, Cards), Is.EqualTo(1));
            Assert.That(running.CountOf(PieceKind.Verify, Cards), Is.EqualTo(0));
            Assert.That(KanbanFilter.All.RunningCount(Cards), Is.EqualTo(3));
            Assert.That(bugs.RunningCount(Cards), Is.EqualTo(1));
        });
    }

    [Test]
    public void IsRemembered_InTheViewState_AndAnUnknownKindIsDropped()
    {
        var filter = KanbanFilter.All.WithRunningOnly(true).WithKind(PieceKind.Bug, true);
        var settings = filter.Into(TheseusSettings.Default);
        var stored = settings.ViewFolds[KanbanFilter.ViewFoldsKey];
        var withUnknown = settings with
        {
            ViewFolds = new Dictionary<string, IReadOnlyList<string>> { [KanbanFilter.ViewFoldsKey] = [.. stored, "Spaceship"] },
        };
        var read = KanbanFilter.From(withUnknown);

        Assert.Multiple(() =>
        {
            Assert.That(read.RunningOnly, Is.True);
            Assert.That(read.Kinds, Is.EquivalentTo(new[] { PieceKind.Bug }));
            Assert.That(KanbanFilter.From(TheseusSettings.Default).IsAll, Is.True);
        });
    }
}
