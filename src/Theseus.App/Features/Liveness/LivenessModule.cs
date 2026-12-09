using System.Windows;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Features;
using Theseus.Core.Liveness;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;

namespace Theseus.App.Features.Liveness;

/// <summary>
/// When each session and sub-agent last did something, which have gone quiet while supposedly
/// working, and when the machine slept. Offers <see cref="ISleepLog"/> to modules listed after it.
/// </summary>
internal sealed class LivenessModule : IFeatureModule
{
    public const int SectionOrder = 15;

    private readonly Func<IPowerNotifications> _power;

    public LivenessModule()
        : this(() => new SystemPowerNotifications())
    {
    }

    public LivenessModule(Func<IPowerNotifications> power) => _power = power;

    public string Name => "Liveness";

    public void Register(FeatureRegistry registry)
    {
        IFeatureSettings featureSettings = registry.Service<IFeatureSettings>();
        LivenessSettings settings = featureSettings.Read<LivenessSettings>(LivenessSettings.Feature)
            .Validated(featureSettings.PathFor(LivenessSettings.Feature));
        TheseusPaths paths = registry.Service<TheseusPaths>();
        ISystemClock clock = registry.Service<ISystemClock>();

        SleepLog sleep = new(SleepLog.PathIn(paths));
        registry.AddService<ISleepLog>(sleep);

        ActivityTracker tracker = new(() => clock.UtcNow, settings);
        registry.Service<ITranscriptFollower>().Subscribe(tracker);

        SleepWatch watch = new(sleep, clock, settings, TimeZoneInfo.Local);
        SleepWatchHost host = new(watch, _power, settings.GapTickInterval);
        LivenessBoard board = new(tracker, sleep, registry.Service<ICardDataStore>(), registry.Service<ICardLog>(), clock, settings);
        ActivitySectionViewModel section = new(registry.Service<DetailDrawerViewModel>());

        registry.Add<IRefreshParticipant>(new LivenessParticipant(watch, host.Start, board, section));
        registry.Add<ResourceDictionary>(new LivenessResources());
        registry.Add(new DrawerSectionRegistration("Activity", SectionOrder, section));

        TheseusLog.Information(
            "Liveness: quiet after {Between} between tool calls and {During} during one, probably dead after {Gone}, all awake time; sleep recorded in {Path}",
            settings.QuietBetweenToolCalls, settings.QuietDuringToolCall, settings.GoneAfter, sleep.Path);

        if (Application.Current is { } application)
        {
            application.Exit += (_, _) => host.Dispose();
        }
    }
}
