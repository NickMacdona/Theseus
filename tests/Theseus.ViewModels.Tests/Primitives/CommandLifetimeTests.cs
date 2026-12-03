using System.Runtime.CompilerServices;
using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class CommandLifetimeTests
{
    [Test]
    public void ACommandNobodyHolds_IsCollected_ThoughItsOwnerLivesOn()
    {
        ChangingOwner owner = new();

        WeakReference command = MakeAndDrop(owner);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.That(command.IsAlive, Is.False, "a view model that outlives its commands must not keep each one it was ever given");
        GC.KeepAlive(owner);
    }

    [Test]
    public void ACommandStillHeld_GoesOnHearingItsOwner()
    {
        ChangingOwner owner = new();
        Command command = new(_ => { }, _ => true, owner);
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        GC.Collect();
        owner.Change("Busy");

        Assert.That(raised, Is.EqualTo(1));
    }

    [Test]
    public void ManyChangesOnAnotherThread_QueueOnePostUntilItHasRun()
    {
        RecordingContext window = new();
        ChangingOwner owner = new();
        Command command = WithContext(window, () => new Command(_ => { }, _ => true, owner));
        int raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        Task.Run(() =>
        {
            for (int change = 0; change < 1000; change++)
            {
                owner.Change("Busy");
            }
        }).Wait();

        Assert.That(window.Posted, Has.Count.EqualTo(1), "a burst of changes must not bury the window's thread");

        window.RunPosted();
        Task.Run(() => owner.Change("Busy")).Wait();

        Assert.Multiple(() =>
        {
            Assert.That(raised, Is.EqualTo(1));
            Assert.That(window.Posted, Has.Count.EqualTo(1), "once the post has run, the next change posts again");
        });
    }

    [Test]
    public void ACommandNothingListensTo_PostsNothing()
    {
        RecordingContext window = new();
        ChangingOwner owner = new();
        Command command = WithContext(window, () => new Command(_ => { }, _ => true, owner));

        Task.Run(() => owner.Change("Busy")).Wait();

        Assert.That(window.Posted, Is.Empty);
        GC.KeepAlive(command);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MakeAndDrop(ChangingOwner owner)
    {
        string text = new('x', 10_000);
        return new WeakReference(new Command(_ => _ = text.Length, _ => true, owner));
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
