using System.IO;
using System.Windows;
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
    private readonly Func<TheseusPaths, string>? _hookExecutablePath;

    public LocksModule()
    {
    }

    /// <param name="pack">Used instead of the registry's pack binding.</param>
    /// <param name="hookExecutablePath">Used instead of the hook beside the launcher kit.</param>
    internal LocksModule(PackBinding pack, Func<TheseusPaths, string> hookExecutablePath)
    {
        _pack = pack;
        _hookExecutablePath = hookExecutablePath;
    }

    public string Name => "Locks";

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

        Func<TheseusPaths, string> hook = _hookExecutablePath ?? HookBesideLauncherKit;
        registry.Add<ILaunchContributor>(new LockGuardContributor(() => hook(paths), settings.ShellToolMatcher));

        LocksPanelViewModel panel = new(service, registry.Service<IRefreshRequests>());

        registry.Add<ResourceDictionary>(new LocksResources());
        registry.Add(new PanelRegistration("Locks", PanelOrder, panel));
        registry.Add<IRefreshParticipant>(new LocksParticipant(service, store, panel, TimeZoneInfo.Local));
    }

    /// <summary>The hook the board's own registration runs: the one in the launcher kit the composition root prepared.</summary>
    private static string HookBesideLauncherKit(TheseusPaths paths) => LaunchComposer.HookBeside(
        LauncherKit.Prepare(Path.Combine(AppContext.BaseDirectory, "Theseus.Launcher.exe"), paths.LauncherDirectory));
}
