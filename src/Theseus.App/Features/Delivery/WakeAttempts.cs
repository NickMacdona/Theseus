namespace Theseus.App.Features.Delivery;

/// <summary>
/// The messages a session has already been woken for, shared by the automatic idle wake and the
/// owner's "Deliver now", so a message the owner pushed is not typed for again on the next refresh.
/// </summary>
internal sealed class WakeAttempts
{
    private readonly HashSet<string> _attempted = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <returns>True the first time a message is recorded.</returns>
    public bool Record(string messageId)
    {
        lock (_gate)
        {
            return _attempted.Add(messageId);
        }
    }

    public bool Contains(string messageId)
    {
        lock (_gate)
        {
            return _attempted.Contains(messageId);
        }
    }
}
