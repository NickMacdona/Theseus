using System.IO;
using Theseus.Model.Stopping;

namespace Theseus.App.ViewModels;

/// <summary>Whether each card's menu offers to rename its handover file to match its title.</summary>
/// <param name="handoffs">Each card's handover file.</param>
/// <param name="busy">The cards whose sessions are running or starting.</param>
public sealed class HandoffRenameOffers(IReadOnlyDictionary<WorkstreamCardViewModel, string> handoffs, IReadOnlySet<string> busy)
{
    /// <summary>Tells every card its offer.</summary>
    public void Show()
    {
        foreach ((WorkstreamCardViewModel card, string file) in handoffs)
        {
            card.HandoffRenameTo = For(card) ?? string.Empty;
        }
    }

    /// <summary>The name the card's handover file would be renamed to, or null when no rename is offered.</summary>
    public string? For(WorkstreamCardViewModel card)
    {
        string file = handoffs[card];
        string target = HandoffRename.Target(file, card.Title);
        bool shared = handoffs.Any(entry => entry.Key != card && string.Equals(entry.Value, file, StringComparison.OrdinalIgnoreCase));

        return HandoffRename.Offered(file, card.Title, busy.Contains(card.Key), shared, File.Exists(file), File.Exists(target));
    }
}
