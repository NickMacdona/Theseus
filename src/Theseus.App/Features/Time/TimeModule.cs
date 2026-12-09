using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.AgentTime;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Time;

/// <summary>
/// Agent time measured from transcripts beside the attended time the board samples: a badge per
/// card, a drawer section, and a side panel that exports agent time per ticket per day.
/// </summary>
internal sealed class TimeModule : IFeatureModule
{
    public const int PanelOrder = 60;

    public const int SectionOrder = 60;

    public string Name => "Time";

    public void Register(FeatureRegistry registry)
    {
        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();
        IFeatureSettings settings = registry.Service<IFeatureSettings>();
        ITranscriptFollower follower = registry.Service<ITranscriptFollower>();
        ICardDataStore store = registry.Service<ICardDataStore>();
        IRefreshRequests refresh = registry.Service<IRefreshRequests>();
        BoardViewModel board = registry.Service<BoardViewModel>();
        DetailDrawerViewModel drawer = registry.Service<DetailDrawerViewModel>();

        AgentTimeRules rules = AgentTimeRules.Create(settings.Read<TimeSettings>(TimeSettings.Feature), settings.PathFor(TimeSettings.Feature));
        AgentTimePaths timePaths = new(paths.DataDirectory);

        AgentTimeTracker tracker = new(follower, store, rules, clock);
        follower.Subscribe(tracker);

        AgentTimeService service = new(tracker, new CardTimeStore(store), new AttendedTimeReader(registry.Service<AttentionLog>().FilePath),
            new SleepLog(timePaths.SleepFile), registry.Service<IRunLog>(), clock, TimeZoneInfo.Local);
        TimeExportLedger ledger = new(timePaths.ExportLedgerFile);
        TimePoster poster = new(registry.Service<PackBinding>(), new PackActionRunner(), ledger, clock);

        TheseusLog.Information("Time: {Posting}", poster.Availability);

        TimeSectionViewModel section = new(service, refresh, key => board.Card(key)?.Workstream.JiraKeys.FirstOrDefault());
        TimePanelViewModel panel = new(service, new TimeExporter(service, ledger, timePaths, clock), ledger, poster);

        drawer.PropertyChanged += async (_, change) =>
        {
            if (change.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                await section.ShowAsync(drawer.Key);
            }
        };

        registry.Add<IRefreshParticipant>(new TimeParticipant(service, section, panel));
        registry.Add<ResourceDictionary>(new TimeResources());
        registry.Add(new PanelRegistration("Time", PanelOrder, panel));
        registry.Add(new DrawerSectionRegistration("Time", SectionOrder, section));

        if (Application.Current is { } application)
        {
            // Exit is raised after the refresh pipeline has been disposed, so no refresh starts a replay after this.
            application.Exit += (_, _) => tracker.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
