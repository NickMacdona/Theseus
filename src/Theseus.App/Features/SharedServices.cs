using System.Windows.Threading;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Lineage;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Features;
using Theseus.Core.Lineage;
using Theseus.Core.Liveness;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features;

/// <summary>
/// The single place shared services are offered to feature modules. A module reads them with
/// <c>registry.Service&lt;T&gt;()</c> and fails at startup, naming the type, when one is missing.
/// To offer another, add it here: the application and the composition test both register through
/// this, so a service a module needs cannot be present in one and missing from the other.
/// </summary>
internal sealed record SharedServices(
    TheseusPaths Paths,
    ISystemClock Clock,
    ISettingsStore Settings,
    IPlanStore Plans,
    IRunLog Runs,
    IStopRequestStore StopRequests,
    BoardViewModel Board,
    SessionsViewModel Sessions,
    ShellViewModel Shell,
    IRefreshRequests RefreshRequests,
    ISessionMailbox Mailbox,
    MessageKinds MessageKinds,
    PackBinding Pack,
    ITranscriptFollower Transcripts,
    IOwnerDesktop Desktop,
    LaunchCoordinator? Launcher = null)
{
    public void AddTo(FeatureRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.AddService(Paths);
        registry.AddService(Clock);
        registry.AddService(Settings);
        registry.AddService(Plans);
        registry.AddService(Runs);
        registry.AddService(StopRequests);
        registry.AddService(Board);
        registry.AddService(Sessions);
        registry.AddService(Shell);
        registry.AddService(Shell.Drawer);
        registry.AddService<ICardDataStore>(new CardDataStore(Paths.CardsRoot));
        registry.AddService<ICardLog>(new CardLog(Paths.CardsRoot));
        registry.AddService<IFeatureSettings>(new FeatureSettings(Paths.FeaturesDirectory));
        registry.AddService(RefreshRequests);
        registry.AddService(new WorkLog(Paths.WorkFile));
        registry.AddService(new AttentionLog(Paths.AttentionFile));
        registry.AddService<ISleepLog>(new SleepLog(SleepLog.PathIn(Paths)));
        registry.AddService(Mailbox);
        registry.AddService(MessageKinds);
        registry.AddService(Pack);
        registry.AddService(Transcripts);
        registry.AddService(Desktop);
        registry.AddService(new SessionIndex(Paths.SessionIndexDirectory));
        registry.AddService(new SessionsSeen(Paths.SessionsSeenDirectory));
        registry.AddService<ICardCreator>(new BoardCardCreator(
            new CardMaker(Plans, new TabColourAllocator(), () => Clock.UtcNow), Shell, Plans, Dispatcher.CurrentDispatcher));
        registry.AddService<IForkLauncher>(Launcher is null ? new MissingForkLauncher() : new CoordinatorForkLauncher(Launcher));
    }
}
