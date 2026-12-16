using System.Collections.ObjectModel;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Inbox;

/// <summary>What a guest read off the UI thread during one refresh.</summary>
/// <param name="WaitingByCard">How many of its things wait on the owner, by card key. They count in the card's inbox badge.</param>
/// <param name="Apply">Brings the guest's rows into line with what was read. Called on the UI thread.</param>
public sealed record InboxGuestRead(IReadOnlyDictionary<string, int> WaitingByCard, Action Apply);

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
