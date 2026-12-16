using System.Collections.ObjectModel;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Inbox;

/// <summary>What a guest read off the UI thread during one refresh.</summary>
/// <param name="Waiting">Its things waiting on the owner, one per row. They count in the card's inbox badge and are announced on the desktop.</param>
/// <param name="Apply">Brings the guest's rows into line with what was read. Called on the UI thread.</param>
public sealed record InboxGuestRead(IReadOnlyList<WaitingItem> Waiting, Action Apply)
{
    public IReadOnlyDictionary<string, int> WaitingByCard { get; } = Waiting
        .GroupBy(item => item.CardKey, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Another feature's things that wait on the owner, shown in the Inbox panel beside the inbox's own
/// items and counted with them. Each row is the guest's own view model, drawn by the guest's own
/// template and carrying its own actions.
/// </summary>
public interface IInboxGuest
{
    /// <summary>One row per waiting thing, oldest first. Changed only on the UI thread.</summary>
    ObservableCollection<object> Rows { get; }

    Task<InboxGuestRead> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken);
}

/// <summary>
/// Where a module listed after Inbox adds its guest at startup:
/// <c>registry.Service&lt;InboxGuests&gt;().Add(guest)</c>. A registry service.
/// </summary>
public sealed class InboxGuests(InboxPanelViewModel panel)
{
    public IReadOnlyList<IInboxGuest> All => panel.Guests;

    public void Add(IInboxGuest guest) => panel.AddGuest(guest);
}
