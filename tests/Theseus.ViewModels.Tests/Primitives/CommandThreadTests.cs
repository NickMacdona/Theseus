using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class CommandThreadTests
{
    [Test]
    public void AChangeReportedOnAnotherThread_IsRaisedOnTheThreadThatMadeTheCommand()
    {
        RecordingContext window = new();
        ChangingOwner owner = new();
        Command command = WithContext(window, () => new Command(_ => { }, _ => true, owner));
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        Task.Run(() => owner.Change("Busy")).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(raised, Is.Zero, "a button bound to it must not be told on a worker thread");
            Assert.That(window.Posted, Has.Count.EqualTo(1));
        });

        window.RunPosted();

        Assert.That(raised, Is.EqualTo(1));
    }

    [Test]
    public void AChangeReportedOnTheThreadThatMadeIt_IsRaisedAtOnce()
    {
        RecordingContext window = new();
        Command command = WithContext(window, () => new Command(_ => { }));
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        WithContext(window, () =>
        {
            command.RaiseCanExecuteChanged();
            return 0;
        });

        Assert.Multiple(() =>
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(window.Posted, Is.Empty);
        });
    }

    private static T WithContext<T>(SynchronizationContext context, Func<T> work)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);

        try
        {
            return work();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }
}
