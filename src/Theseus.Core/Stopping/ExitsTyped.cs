namespace Theseus.Core.Stopping;

/// <summary>
/// The stops Theseus has already typed /exit for, held for the life of the board. Typing it twice
/// into one stop would land in a session that had moved on to something else, and there is no
/// taking a keystroke back.
///
/// A stop is its session and the moment it was asked. Remembering the session alone meant a session
/// resumed under the same identifier was never closed by a later stop for the rest of the board's run.
/// </summary>
public sealed class ExitsTyped
{
    private readonly HashSet<(string Session, long AskedUtcTicks)> _stops = [];

    public bool AlreadyTyped(PendingStopRequest? request) =>
        request is not null && _stops.Contains(Key(request));

    public void Typed(PendingStopRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        _stops.Add(Key(request));
    }

    private static (string Session, long AskedUtcTicks) Key(PendingStopRequest request) =>
        (request.SessionId.ToUpperInvariant(), request.RequestedUtc.UtcTicks);
}
