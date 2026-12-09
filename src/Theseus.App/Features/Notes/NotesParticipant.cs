using Theseus.Core.Refresh;

namespace Theseus.App.Features.Notes;

/// <summary>Re-reads the thread of the card on show, so a note's state moves on from queued to handed to seen while the drawer is open.</summary>
internal sealed class NotesParticipant(NoteThread thread, NotesSectionViewModel section) : IRefreshParticipant
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    public string Name => "notes";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (section.ShownKey is not { } shown)
        {
            return _ => { };
        }

        IReadOnlyList<NoteRow> rows = await thread.ReadAsync(shown, cancellationToken).ConfigureAwait(false);

        return _ => section.Apply(shown, rows);
    }
}
