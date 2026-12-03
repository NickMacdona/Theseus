using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Locks;
using Theseus.Model.Persistence;
using Theseus.Model.Sessions;
using Theseus.Model.Settings;

namespace Theseus.App.Composition;

/// <summary>Locks: the machine's shared locks, their history, the sweep that frees a dead holder's, and the lock strip.</summary>
public sealed class LocksModule(StartupState startup)
{
    /// <summary>Registers the locks' objects.</summary>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<DockerTestContainers>();
        services.AddSingleton(provider => new LockHistory(Path.Combine(startup.DataDirectory, "locks-history.jsonl")));
        services.AddSingleton(provider =>
        {
            SystemClock clock = provider.GetRequiredService<SystemClock>();
            StoreHealth storeHealth = provider.GetRequiredService<StoreHealth>();
            BoardSnapshotSource snapshots = provider.GetRequiredService<BoardSnapshotSource>();
            LinkBook links = provider.GetRequiredService<LinkBook>();

            return new LockBook(
                new LockStateStore(Path.Combine(startup.DataDirectory, "locks.json"), storeHealth),
                provider.GetRequiredService<LockHistory>(),
                new RegistryLockLiveness(new ProcessProbe(), new SessionRegistryReader(SessionRegistryReader.DefaultDirectory, new ProcessProbe()), clock),
                clock,
                new WindowsProcessTree(new ProcessProbe()),
                OrphanCleaner.ForThisMachine(new ProcessProbe(), provider.GetRequiredService<DockerTestContainers>()),
                cardFamily: card => RunFamily.Of(card, snapshots.Current, links.Active),
                tableStore: new ResourceTableStore(Path.Combine(startup.DataDirectory, "resources.json"), storeHealth));
        });
        services.AddSingleton(provider =>
        {
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

            return new LocksViewModel(provider.GetRequiredService<LockBook>(), () => DateTimeOffset.UtcNow,
                ticket => LockColours.For(ticket, shell.Board.Cards), provider.GetRequiredService<DockerTestContainers>(),
                (ticket, now) => LockIdle.For(ticket, shell.Board.Cards, now)) { Settings = provider.GetRequiredService<SettingsStore>() };
        });
    }

    /// <summary>Starts the sweep, and gives the shell the lock strip, which shares the right-hand side with the chains.</summary>
    public void Wire(IServiceProvider services)
    {
        ShellViewModel shell = services.GetRequiredService<ShellViewModel>();
        ChainsViewModel chains = services.GetRequiredService<ChainsViewModel>();
        services.GetRequiredService<DockerTestContainers>();
        services.GetRequiredService<LockHistory>();
        LockBook locks = services.GetRequiredService<LockBook>();

        startup.LockSweep = new Timer(_ => locks.Sweep(), null, TimeSpan.Zero, TimeSpan.FromSeconds(15));
        LocksViewModel strip = services.GetRequiredService<LocksViewModel>();
        startup.Locks = strip;
        shell.Locks = strip;
        shell.LockBook = locks;

        // Locks and Chains share the right-hand side and never sit side by side: with the sessions
        // panel open as well, two would leave the board one column wide.
        strip.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LocksViewModel.IsOpen) && strip.IsOpen)
            {
                chains.IsOpen = false;
            }
        };
        chains.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ChainsViewModel.IsOpen) && chains.IsOpen)
            {
                strip.IsOpen = false;
            }
        };
    }
}
