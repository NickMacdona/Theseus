using System.Runtime.CompilerServices;
using Theseus.ViewModels.Primitives;

namespace Theseus.ViewModels.Tests.Primitives;

public sealed class CommandSetTests
{
    [Test]
    public void RaiseAll_TellsEveryCommandItKeeps_ToAskAgain()
    {
        CommandSet set = new();
        Command first = set.Track(new Command(_ => { }));
        ReasonedCommand second = set.Track(new ReasonedCommand(_ => { }, _ => null));
        int raised = 0;
        first.CanExecuteChanged += (_, _) => raised++;
        second.CanExecuteChanged += (_, _) => raised++;

        set.RaiseAll();

        Assert.That(raised, Is.EqualTo(2));
    }

    [Test]
    public void ACommandNothingElseHolds_IsLetGo()
    {
        CommandSet set = new();
        WeakReference made = TrackOne(set);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        set.RaiseAll();

        Assert.Multiple(() =>
        {
            Assert.That(made.IsAlive, Is.False, "a card's commands go when the card does");
            Assert.That(set.Count, Is.Zero);
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference TrackOne(CommandSet set) => new(set.Track(new Command(_ => { })));
}
