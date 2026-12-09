using Theseus.App.ViewModels;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Tests.Views;

namespace Theseus.Tests.Features;

/// <summary>What a card needs done before its launch: awaited off the UI thread, shown on the card, and able to refuse.</summary>
[TestFixture]
public class LaunchPreparationTests
{
    [Test]
    public async Task PrepareAsync_RunsPreparersInOrderOffTheCallingThreadAndStopsAtTheFirstRefusal()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        Workstream card = WpfHost.Run(() => Card(fixture));
        Preparer first = new("first");
        Preparer second = new("second") { Refusal = "its worktree is on another branch." };
        Preparer third = new("third");
        fixture.Launcher.Preparers = [first, second, third];

        string? refusal = await WpfHost.Run(() => fixture.Launcher.PrepareAsync(card, CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.EqualTo("Card one did not start: its worktree is on another branch."));
            Assert.That((first.Calls, second.Calls, third.Calls), Is.EqualTo((1, 1, 0)));
            Assert.That(first.ThreadName, Is.Not.EqualTo("WPF test host"), "a preparer never runs on the UI thread");
        });
    }

    [Test]
    public async Task PrepareAsync_TurnsAPreparerThatThrowsIntoThatCardsRefusal()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        Workstream card = WpfHost.Run(() => Card(fixture));
        fixture.Launcher.Preparers = [new Preparer("broken") { Failure = new IOException("The disk is full.") }];

        string? refusal = await fixture.Launcher.PrepareAsync(card, CancellationToken.None);

        Assert.That(refusal, Is.EqualTo("Card one did not start: preparing it failed: The disk is full."));
    }

    [Test]
    public async Task Impediment_IsTheLocatorsOwnAccountOfEveryPlaceItTried()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        Assert.That(fixture.Launcher.Impediment, Is.EqualTo(ShellFixture.NoClaude.Failure));
    }

    [Test]
    public async Task Start_ShowsTheCardPreparingAndLaunchesItOnlyOnceItsPreparationEnds()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(launchable: true).WithCard("card-one", "Card one"));
        Preparer slow = new("slow") { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        fixture.Launcher.Preparers = [slow];

        (string Action, bool CanStart, string Notice) during = WpfHost.Run(() =>
        {
            fixture.Shell.Refresh();
            WorkstreamCardViewModel card = fixture.Board.Card("card-one")!;
            fixture.Shell.StartCardCommand.Execute(card);

            return (card.PrimaryAction, fixture.Shell.StartCardCommand.CanExecute(card), fixture.Shell.Notice);
        });

        slow.Gate.SetResult();
        await WpfHost.Run(() => fixture.Shell.Preparation);

        (string Action, bool CanStart, string Notice) after = WpfHost.Run(() =>
        {
            WorkstreamCardViewModel card = fixture.Board.Card("card-one")!;

            return (card.PrimaryAction, fixture.Shell.StartCardCommand.CanExecute(card), fixture.Shell.Notice);
        });

        Assert.Multiple(() =>
        {
            Assert.That((during.Action, during.CanStart), Is.EqualTo(("Preparing...", false)));
            Assert.That(during.Notice, Does.Not.Contain("did not start"), "nothing is launched while the card is prepared");
            Assert.That((after.Action, after.CanStart), Is.EqualTo(("Start", true)));
            Assert.That(after.Notice, Does.StartWith("Card one did not start: the terminal would not start"),
                "the launch was attempted once the preparation ended");
            Assert.That(slow.Calls, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Start_OfACardItsPreparationRefusesSaysWhyAndAttemptsNoLaunch()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(launchable: true).WithCard("card-one", "Card one"));
        fixture.Launcher.Preparers = [new Preparer("refusing") { Refusal = "the fetch of sample-repo failed." }];

        WpfHost.Run(() =>
        {
            fixture.Shell.Refresh();
            fixture.Shell.StartCardCommand.Execute(fixture.Board.Card("card-one")!);
        });
        await WpfHost.Run(() => fixture.Shell.Preparation);

        Assert.That(WpfHost.Run(() => fixture.Shell.Notice), Is.EqualTo("Card one did not start: the fetch of sample-repo failed."));
    }

    private static Workstream Card(ShellFixture fixture)
    {
        fixture.Shell.Refresh();

        return fixture.Board.Card("card-one")!.Workstream;
    }

    private sealed class Preparer(string name) : ILaunchPreparer
    {
        public string Name => name;

        public string? Refusal { get; init; }

        public Exception? Failure { get; init; }

        public TaskCompletionSource? Gate { get; init; }

        public int Calls { get; private set; }

        public string? ThreadName { get; private set; }

        public async Task<LaunchPreparation> PrepareAsync(Workstream workstream, CancellationToken cancellationToken)
        {
            Calls++;
            ThreadName = Thread.CurrentThread.Name;

            if (Gate is not null)
            {
                await Gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            if (Failure is not null)
            {
                throw Failure;
            }

            return Refusal is null ? LaunchPreparation.Ready : LaunchPreparation.Refused(Refusal);
        }
    }
}
