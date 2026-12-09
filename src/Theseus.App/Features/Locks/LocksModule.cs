using System.IO;
using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Locks;

/// <summary>
/// Named locks from the pack: one holder each, a waiting list, a hand-over by the owner, and a guard
/// that refuses the commands touching a lock to every card but its holder. <see cref="ILocks"/> is
/// always registered, so a module listed later can ask which locks a card holds; with no locks
/// defined it has none, and nothing else is registered.
/// </summary>
internal sealed class LocksModule : IFeatureModule
{
    public const int PanelOrder = 50;

    private readonly PackBinding? _pack;

    public LocksModule()
    {
    }

    /// <param name="pack">Used instead of the registry's pack binding.</param>
    internal LocksModule(PackBinding pack) => _pack = pack;

    public string Name => "Locks";

    /// <summary>
    /// Deleting a card is as explicit as archiving it: what it held is given up. The card's own log
    /// goes with the card, so what was released is said on the board and in the application log.
    /// </summary>
    internal static async Task ReleaseForDeletedCardAsync(ILocks locks, string cardKey, Action<string> notice, IRefreshRequests refresh)
    {
        try
        {
            IReadOnlyList<string> changes = await locks.CardRemovedAsync(cardKey, CancellationToken.None).ConfigureAwait(true);

            if (changes.Count > 0)
            {
                notice($"Deleted {cardKey}: {string.Join("; ", changes)}.");
                refresh.Request($"the deleted card {cardKey} gave up locks");
            }
        }
        catch (Exception exception)
        {
            // Nobody awaits a card's removal, so whatever went wrong would otherwise be lost, and the
            // card cannot be brought back to try again.
            TheseusLog.Error(exception, "The locks of the deleted card {Card} could not be released", cardKey);
            notice($"Deleted {cardKey}, but its locks could not be released: {exception.Message} Release them in the Locks panel.");
        }
    }

    public void Register(FeatureRegistry registry)
    {
        PackBinding pack = _pack ?? registry.Service<PackBinding>();
        TheseusPaths paths = registry.Service<TheseusPaths>();
        LockPaths lockPaths = LockPaths.In(paths.DataDirectory);
        IReadOnlyList<PackLock> definitions = pack is PackBinding.Loaded loaded ? loaded.Manifest.Locks : [];
        LockStore store = new(lockPaths, definitions);
        LockService service = new(store, registry.Service<ICardLog>(), registry.Service<ISessionMailbox>(),
            registry.Service<MessageKinds>(), registry.Service<ISystemClock>(), TimeZoneInfo.Local);

        registry.AddService<ILocks>(service);

        if (definitions.Count == 0)
        {
            TheseusLog.Information("Locks are off: {Reason}", pack switch
            {
                PackBinding.None => "no pack is configured",
                PackBinding.Invalid => "the configured pack is invalid",
                _ => "the loaded pack defines no locks",
            });

            // Sessions still running from an earlier start keep their guard; with nothing to protect
            // any more it should let them be rather than report a missing file on every command.
            if (pack is not PackBinding.Invalid && File.Exists(lockPaths.DefinitionsFile))
            {
                AtomicFile.WriteAllText(lockPaths.DefinitionsFile, LockFiles.DefinitionsJson([]));
            }

            return;
        }

        LocksSettings settings = registry.Service<IFeatureSettings>().Read<LocksSettings>(LocksSettings.FeatureName);

        if (string.IsNullOrWhiteSpace(settings.ShellToolMatcher))
        {
            throw new InvalidOperationException(
                $"{registry.Service<IFeatureSettings>().PathFor(LocksSettings.FeatureName)}: shellToolMatcher must name the shell tools the lock guard checks.");
        }

        foreach (string note in store.PrepareAsync(CancellationToken.None).GetAwaiter().GetResult())
        {
            TheseusLog.Information("Locks: {Note}", note);
        }

        TheseusLog.Information("Locks on: {Locks}; the guard checks the tools matching {Matcher}; state in {Folder}",
            string.Join(", ", store.Names), settings.ShellToolMatcher, lockPaths.Folder);

        foreach (MessageKindInfo kind in LockMessages.Kinds)
        {
            registry.Add(kind);
        }

        foreach (IMcpTool tool in LockTools.Create(service, registry.Service<ISystemClock>(), TimeZoneInfo.Local))
        {
            registry.Add(tool);
        }

        registry.Add<ILaunchContributor>(new LockGuardContributor(settings.ShellToolMatcher));

        ShellViewModel shell = registry.Service<ShellViewModel>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();

        registry.Service<BoardViewModel>().CardRemoved += (_, cardKey) =>
            _ = ReleaseForDeletedCardAsync(service, cardKey, shell.Warn, refresh);

        LocksPanelViewModel panel = new(service, registry.Service<IRefreshRequests>());

        registry.Add<ResourceDictionary>(new LocksResources());
        registry.Add(new PanelRegistration("Locks", PanelOrder, panel));
        registry.Add<IRefreshParticipant>(new LocksParticipant(service, store, panel, TimeZoneInfo.Local));
    }
}
