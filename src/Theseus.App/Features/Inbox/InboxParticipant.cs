using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Inbox;

/// <summary>Reads the inbox off the UI thread and shows it in the panel, on the cards and in the drawer.</summary>
internal sealed class InboxParticipant(
    IInbox inbox, InboxPanelViewModel panel, InboxDrawerSectionViewModel drawer, InboxGuests? guests = null) : IRefreshParticipant
{
    public const string BadgeSlot = "inbox.waiting";

    public const int BadgeOrder = 50;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public string Name => "inbox";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<InboxItem> open = await inbox.ListOpenAsync(cancellationToken).ConfigureAwait(false);
        string? drawerCard = drawer.CardKey;
        IReadOnlyList<InboxItem> drawerItems = drawerCard is null
            ? []
            : await inbox.ListForCardAsync(drawerCard, cancellationToken).ConfigureAwait(false);

        Dictionary<string, string> titles = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            titles.TryAdd(card.Key, card.Title);
        }

        Dictionary<string, int> counts = open
            .GroupBy(item => item.CardKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        List<InboxGuestRead> guestReads = [];

        foreach (IInboxGuest guest in guests?.All ?? [])
        {
            InboxGuestRead read = await guest.GatherAsync(snapshot, cancellationToken).ConfigureAwait(false);

            guestReads.Add(read);

            foreach (KeyValuePair<string, int> waiting in read.WaitingByCard)
            {
                counts[waiting.Key] = counts.GetValueOrDefault(waiting.Key) + waiting.Value;
            }
        }

        return surface =>
        {
            panel.Show(open, key => titles.TryGetValue(key, out string? title) ? title : key, snapshot.NowUtc);

            foreach (InboxGuestRead read in guestReads)
            {
                read.Apply();
            }

            foreach (string key in titles.Keys)
            {
                if (counts.TryGetValue(key, out int count))
                {
                    surface.SetFacet(key, CardFacet.Badge(BadgeSlot, BadgeOrder, new InboxBadge(count)));
                }
                else
                {
                    surface.ClearFacet(key, BadgeSlot);
                }
            }

            drawer.Show(drawerCard, drawerItems);
        };
    }
}
