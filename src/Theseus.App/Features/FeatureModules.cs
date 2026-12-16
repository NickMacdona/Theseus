using Theseus.App.Features.Board;
using Theseus.App.Features.Delivery;
using Theseus.App.Features.Events;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Lineage;
using Theseus.App.Features.Links;
using Theseus.App.Features.Liveness;
using Theseus.App.Features.Locks;
using Theseus.App.Features.Notes;
using Theseus.App.Features.Pack;
using Theseus.App.Features.Proposals;
using Theseus.App.Features.Review;
using Theseus.App.Features.Stream;
using Theseus.App.Features.Time;
using Theseus.App.Features.Walk;
using Theseus.Core.Features;

namespace Theseus.App.Features;

/// <summary>
/// Every feature module, in the order it registers. The order decides the order of side panels
/// and tools with equal weight, and a module may only read services added before it runs.
/// </summary>
internal static class FeatureModules
{
    public static IReadOnlyList<IFeatureModule> All { get; } =
    [
        new BoardModule(),
        new DeliveryModule(),
        new PackModule(),
        new StreamModule(),
        new EventsModule(),
        new LinksModule(),
        new NotesModule(),
        new InboxModule(),
        new LineageModule(),
        new ProposalsModule(),
        new ReviewModule(),
        new LocksModule(),
        new WalkModule(),
        new TimeModule(),
        new LivenessModule(),
    ];
}
