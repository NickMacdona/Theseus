using System.IO;
using System.Windows;
using System.Windows.Threading;
using Theseus.App.Features.Notes;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Persistence;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Core.Settings;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Lineage;

/// <summary>
/// Context lineage: checkpoints of a card's session, splitting a card into forks of that session,
/// the tree of what came from what, and telling forks what their parent checkpointed after the split.
/// </summary>
internal sealed class LineageModule : IFeatureModule
{
    public const int PanelOrder = 30;

    public const int DrawerOrder = 30;

    public string Name => "Lineage";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        IPlanStore plans = registry.Service<IPlanStore>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        ShellViewModel shell = registry.Service<ShellViewModel>();
        BoardViewModel board = registry.Service<BoardViewModel>();
        SessionsViewModel sessions = registry.Service<SessionsViewModel>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();
        IFeatureSettings featureSettings = registry.Service<IFeatureSettings>();
        IForkLauncher launcher = registry.Service<IForkLauncher>();
        SessionIndex index = registry.Service<SessionIndex>();

        LineageSettings settings = featureSettings.Read<LineageSettings>(LineageSettings.FeatureName)
            .Validated(featureSettings.PathFor(LineageSettings.FeatureName), File.Exists);

        TheseusLog.Information(
            "Lineage feature on: tidy guide {TidyGuide}, context window {ContextWindow}, fork start timeout {Timeout} s",
            settings.TidyGuide ?? "not set", settings.ContextWindowTokens?.ToString() ?? "not set", settings.ForkStartTimeoutSeconds);

        if (launcher.Impediment == MissingForkLauncher.Reason)
        {
            TheseusLog.Warning("Lineage: every split will be refused. {Reason}", MissingForkLauncher.Reason);
        }

        LineageStore store = new(registry.Service<ICardDataStore>(), paths.CardsRoot);
        LineageBook book = new();
        LineageService service = new(store, book, registry.Service<ISessionMailbox>(), registry.Service<MessageKinds>(), settings,
            () => clock.UtcNow);
        BoardSplitHost host = new(launcher, registry.Service<ICardCreator>(), plans, registry.Service<IRunLog>(), board,
            Dispatcher.CurrentDispatcher);
        SplitService split = new(host, store, book, registry.Service<SessionsSeen>(),
            sessionId => LaunchCoordinator.TranscriptExists(paths.ProjectsDirectory, sessionId), () => clock.UtcNow, settings.ForkStartTimeout);

        registry.AddService(split);

        // The index outlives a deleted card; its plan file does not, and that is what says the card is still one.
        LineageObserver observer = new(store, book,
            sessionId => index.Find(sessionId)?.CardKey is { } cardKey && File.Exists(plans.PathFor(cardKey)) ? cardKey : null);
        observer.CheckpointChanged += cardKey => refresh.Request($"checkpoint on {cardKey}");
        registry.Service<ITranscriptFollower>().Subscribe(observer);

        foreach (MessageKindInfo kind in LineageText.Kinds)
        {
            registry.Add(kind);
        }

        PlanWorkstreams workstreams = new(plans, new BoardStore(paths.BoardFile), registry.Service<ISettingsStore>());
        SessionRegistryReader registryReader = new(paths.SessionsDirectory, new ProcessProbe());

        registry.Add<IMcpTool>(new LineageTool(store, new BoardCardDirectory(workstreams.Read, () => registryReader.Read().Live)));
        registry.Add<ILaunchContributor>(new LineageLaunchContributor(book));

        void OpenCard(string key)
        {
            if (board.Card(key) is { } card)
            {
                shell.SelectCardCommand.Execute(card);
            }
        }

        LineagePanelViewModel panel = new(OpenCard);
        LineageSectionViewModel section = new(service, split, book, refresh, () => sessions.Snapshot.Live, OpenCard);

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                section.ShowCard(drawer.Key);
            }
        };

        registry.Add<ResourceDictionary>(new LineageResources());
        registry.Add(new PanelRegistration("Lineage", PanelOrder, panel));
        registry.Add(new DrawerSectionRegistration("Lineage", DrawerOrder, section));
        registry.Add<IRefreshParticipant>(new LineageParticipant(store, book, service, panel, section));
    }
}
