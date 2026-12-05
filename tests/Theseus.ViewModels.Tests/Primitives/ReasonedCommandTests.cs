using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class ReasonedCommandTests
{
    [Test]
    public void WhyNot_FollowsTheReason_EachTimeItIsAsked()
    {
        string? reason = "No card is selected.";
        ReasonedCommand command = new(_ => { }, _ => reason);

        bool before = command.CanExecute(null);
        string? whyBefore = command.WhyNot;
        reason = null;
        bool after = command.CanExecute(null);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.False);
            Assert.That(whyBefore, Is.EqualTo("No card is selected."));
            Assert.That(after, Is.True);
            Assert.That(command.WhyNot, Is.Null);
        });
    }

    [Test]
    public void WhenItsOwnerReportsAChange_ItSaysItsAnswerMayHaveChanged()
    {
        ChangingOwner owner = new();
        ReasonedCommand command = new(_ => { }, _ => null, owner);
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        owner.Change("Selected");

        Assert.That(raised, Is.EqualTo(1));
    }

    [Test]
    public void ANewReason_IsReportedAsAChangeOfWhyNot()
    {
        string? reason = null;
        ReasonedCommand command = new(_ => { }, _ => reason);
        List<string?> changed = [];
        command.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        command.CanExecute(null);
        reason = "It is running.";
        command.CanExecute(null);
        command.CanExecute(null);

        Assert.That(changed, Is.EqualTo(new[] { nameof(ReasonedCommand.WhyNot) }));
    }
}
