using Theseus.Core.Domain;
using Theseus.Core.Notes;
using Theseus.Core.Sessions;

namespace Theseus.Tests.Notes;

internal static class NoteFixtures
{
    public static readonly DateTimeOffset Now = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    public static NoteCard Card(string key, string title, CardSessionState state = CardSessionState.None, bool archived = false) =>
        new(key, title, "Doing", "Work", archived, state == CardSessionState.None ? null : $"session-{key}", state);

    public static Workstream Workstream(string key, string title, string? sessionId = null, bool archived = false) =>
        new(key, title, "#208DD7", false, @"C:\work\repo", [], "Carry on.", 0, "Doing", false, false, archived,
            sessionId, [], null, Now)
        {
            Area = "Work",
        };

    public static LiveSession Live(string sessionId, string status) =>
        new(4242, sessionId, @"C:\work\repo", "sample", status, "cli", Now, Now, Now);

    public sealed class FixedDirectory(params NoteCard[] cards) : ICardDirectory
    {
        public Task<IReadOnlyList<NoteCard>> CardsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<NoteCard>>(cards);
    }

    public sealed class RecordingRefresh : Theseus.Core.Refresh.IRefreshRequests
    {
        public List<string> Reasons { get; } = [];

        public void Request(string reason) => Reasons.Add(reason);
    }
}
