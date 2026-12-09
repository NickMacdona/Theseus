using Theseus.Core.Domain;
using Theseus.Core.Sessions;

namespace Theseus.Core.Notes;

/// <summary>The cards as read from where they are kept, joined to the sessions running now. Both reads run off the caller's thread.</summary>
/// <param name="workstreams">Every workstream, archived ones included, with its lane and area resolved.</param>
/// <param name="live">The sessions running now.</param>
public sealed class BoardCardDirectory(
    Func<IReadOnlyList<Workstream>> workstreams,
    Func<IReadOnlyList<LiveSession>> live) : ICardDirectory
{
    public Task<IReadOnlyList<NoteCard>> CardsAsync(CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<NoteCard>>(() =>
        {
            IReadOnlyList<LiveSession> running = live();

            return [.. workstreams().Select(card => NoteCard.From(card, running))];
        }, cancellationToken);
}
