using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Pack;

/// <summary>
/// Makes a loaded pack take effect: its launcher wraps every launch, its guards are hooks of every
/// launch, and its stages are offered to other features as <see cref="IPackStages"/> and announced to
/// a card's session when the card enters one. With no pack, or an invalid one, it adds nothing but an
/// empty stage list; an invalid pack already blocks every launch.
/// </summary>
internal sealed class PackModule : IFeatureModule
{
    public string Name => "Pack";

    public void Register(FeatureRegistry registry)
    {
        PackBinding pack = registry.Service<PackBinding>();
        PackStages stages = new(pack);

        registry.AddService<IPackStages>(stages);

        if (pack is not PackBinding.Loaded loaded)
        {
            return;
        }

        PackManifest manifest = loaded.Manifest;

        if (manifest.Launcher is { } launcher)
        {
            registry.Add<ILaunchContributor>(new PackLauncherContributor(launcher));
            TheseusLog.Information("Every launch goes through the pack's launcher: {Command} {Arguments}",
                launcher.Command, string.Join(" ", launcher.Arguments));
        }
        else
        {
            TheseusLog.Information("The pack '{Pack}' has no launcher: sessions start Claude Code directly", manifest.Name);
        }

        if (manifest.Guards.Count > 0)
        {
            GuardHookContributor guards = new(manifest.Guards);

            if (guards.Failure is { } failure)
            {
                TheseusLog.Warning("No session can start until the pack's guards are fixed: {Failure}", failure);
            }

            registry.Add<ILaunchContributor>(guards);
        }

        if (manifest.Stages.Count == 0)
        {
            return;
        }

        ISettingsStore settings = registry.Service<ISettingsStore>();
        BoardViewModel board = registry.Service<BoardViewModel>();

        registry.Add<ILaunchContributor>(new StageOpeningContributor(stages, cardKey =>
            board.Cards.Select(card => card.Workstream).FirstOrDefault(card => string.Equals(card.Key, cardKey, StringComparison.OrdinalIgnoreCase))
                is { } workstream
                ? BoardLanes.Resolve(workstream.Column, BoardLanes.Sanitise(settings.Read().Lanes))
                : null));

        registry.Add(StageMoveParticipant.Kind);
        registry.Add<IRefreshParticipant>(new StageMoveParticipant(stages, registry.Service<ICardDataStore>(),
            registry.Service<ISessionMailbox>(), registry.Service<MessageKinds>(), () => settings.Read().Lanes));
    }
}
