using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class CommandTests
{
    [Test]
    public void WhenItsOwnerReportsAChange_ItSaysItsAnswerMayHaveChanged()
    {
        ChangingOwner owner = new();
        bool allowed = false;
        Command command = new(_ => { }, _ => allowed, owner);
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        allowed = true;
        owner.Change("Selected");

        Assert.Multiple(() =>
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(command.CanExecute(null), Is.True);
        });
    }

    [Test]
    public void WithNoOwner_ItSaysSoOnlyWhenToldTo()
    {
        Command command = new(_ => { });
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        command.RaiseCanExecuteChanged();

        Assert.That(raised, Is.EqualTo(1));
    }

    [Test]
    public void Execute_RunsTheWork_WithItsParameter()
    {
        object? seen = null;
        Command command = new(parameter => seen = parameter);

        command.Execute("card");

        Assert.That(seen, Is.EqualTo("card"));
    }

    [Test]
    public void WithNoCondition_ItCanAlwaysRun()
    {
        Assert.That(new Command(_ => { }).CanExecute(null), Is.True);
    }
}
