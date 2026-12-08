using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>The status bar of a phase or objective row follows its written state, and colour is never its only mark.</summary>
[TestFixture]
public class RollupMarkTests
{
    private static Rollup Of(PlanState? state, bool waiting = false) => new(state, waiting, [], []);

    [Test]
    public void EachWrittenState_HasItsOwnBar()
    {
        Assert.That(new[] { Of(PlanState.Done), Of(PlanState.UnderWay), Of(PlanState.Next), Of(PlanState.Later), Of(null) }
                .Select(rollup => rollup.Mark),
            Is.EqualTo(new[] { RollupMark.Done, RollupMark.UnderWay, RollupMark.Next, RollupMark.Later, RollupMark.NoState }));
    }

    [Test]
    public void SomethingWaitingForYou_TakesTheBar_ButNotTheStateBar()
    {
        Rollup rollup = Of(PlanState.Done, waiting: true);

        Assert.That((rollup.Mark, rollup.StateMark), Is.EqualTo((RollupMark.WaitingForYou, RollupMark.Done)));
    }

    [Test]
    public void EveryBar_HasAWordBesideIt_SoColourIsNeverTheOnlyMark()
    {
        Dictionary<RollupMark, string> words = new[]
            {
                Of(PlanState.Done), Of(PlanState.UnderWay), Of(PlanState.Next), Of(PlanState.Later), Of(null), Of(PlanState.UnderWay, true),
            }
            .ToDictionary(rollup => rollup.Mark, rollup => rollup.Text);

        Assert.That(words.Keys, Is.EquivalentTo(Enum.GetValues<RollupMark>()));
        Assert.That(words.Values, Is.Unique);
        Assert.That(words[RollupMark.WaitingForYou], Does.Contain("Waiting for you"));
    }
}
