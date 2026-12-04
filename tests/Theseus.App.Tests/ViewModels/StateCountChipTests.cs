using Theseus.App.ViewModels;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>A count chip's number is never read with a sign in front of it, such as "– 1 to do" read as minus one.</summary>
[TestFixture]
public class StateCountChipTests
{
    [Test]
    public void TheToDoChip_HasNoMark_AndReadsAsAPlainCount()
    {
        Assert.That(StateCountViewModel.TextOf(StageNodeState.ToDo, 1), Is.EqualTo("1 to do"));
    }

    [Test]
    public void TheNotInProjectChip_HasNoPlus_SoItIsNotReadAsAPositiveNumber()
    {
        Assert.That(StateCountViewModel.TextOf(StageNodeState.NotInProject, 3), Is.EqualTo("3 not in project.md"));
    }

    [Test]
    public void NoChip_StartsWithAMarkThatReadsAsASign()
    {
        foreach (StageNodeState state in StateCountViewModel.States)
        {
            string text = StateCountViewModel.TextOf(state, 2);
            string first = text.Split(' ')[0];

            Assert.That(StateCountViewModel.ReadsAsASign(first), Is.False, $"{state}: {text}");
        }
    }

    [Test]
    public void AChipWithAMarkThatIsNotASign_KeepsIt()
    {
        Assert.That(StateCountViewModel.TextOf(StageNodeState.Done, 7), Is.EqualTo("✓ 7 done"));
    }
}
