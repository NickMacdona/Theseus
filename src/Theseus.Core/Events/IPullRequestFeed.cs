namespace Theseus.Core.Events;

/// <summary>
/// The single surface other features read pull request events through. Subscribe at start-up, from a
/// module listed after Events: <c>registry.Service&lt;IPullRequestFeed&gt;()</c>. Handlers run on a
/// background thread, one event at a time, in the order the events arrived.
/// </summary>
public interface IPullRequestFeed
{
    /// <summary>
    /// Each fact, once per transition. A handler that throws is handed the same fact again on the
    /// source's next poll, as is every other handler, so a handler records what it has done under
    /// <see cref="PullRequestFact.DedupeKey"/>.
    /// </summary>
    IDisposable Subscribe(Func<PullRequestFact, CancellationToken, Task> onFact);

    /// <summary>Every <c>pr.thread</c> item as the source sent it, repeats included.</summary>
    IDisposable SubscribeThreads(Func<PullRequestThread, CancellationToken, Task> onThread);

    /// <summary>Every pull request the ledger holds, by repo and id.</summary>
    Task<IReadOnlyList<PullRequestRecord>> RecordsAsync(CancellationToken cancellationToken);

    /// <summary>The pull request reported under this address, or null when no source has reported it.</summary>
    Task<PullRequestRecord?> FindAsync(string url, CancellationToken cancellationToken);
}
