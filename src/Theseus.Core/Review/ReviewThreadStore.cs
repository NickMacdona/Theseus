using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Theseus.Core.Events;
using Theseus.Core.Persistence;

namespace Theseus.Core.Review;

/// <summary>
/// The review threads the event sources reported, one file per pull request under
/// <c>&lt;data&gt;/review/pull-requests/</c>, with what was decided for each card about each
/// comment. A pull request is one entry however many addresses it is reported under: it is keyed
/// as the ledger keys it, and by its address only until the ledger has it. Not safe for concurrent use: <see cref="ReviewService"/> holds the only instance and
/// serialises every call.
/// </summary>
public sealed class ReviewThreadStore
{
    public const int SchemaVersion = 1;

    private readonly string _folder;
    private readonly Dictionary<string, StoredReviewPullRequest> _pullRequests = new(StringComparer.Ordinal);
    private bool _loaded;

    public ReviewThreadStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        _folder = folder;
    }

    public string Folder => _folder;

    public IReadOnlyCollection<StoredReviewPullRequest> PullRequests => _pullRequests.Values;

    public static string FolderIn(string dataDirectory) => Path.Combine(dataDirectory, "review", "pull-requests");

    public static string KeyFor(string url) => PullRequestUrl.Normalise(url).ToLowerInvariant();

    public string FileFor(string key) =>
        Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24] + ".json");

    public StoredReviewPullRequest? Find(string url) =>
        _pullRequests.Values.FirstOrDefault(pullRequest => pullRequest.IsAt(url));

    public StoredReviewPullRequest? FindByKey(string key) =>
        _pullRequests.TryGetValue(key, out StoredReviewPullRequest? found) ? found : null;

    /// <summary>
    /// Re-keys what is held under an address alone to the identity the ledger now gives that
    /// address, folding it into what is already held under that identity.
    /// </summary>
    /// <returns>The key it was held under and the entry it is part of now; null when nothing was held by address.</returns>
    public async Task<(string OldKey, StoredReviewPullRequest PullRequest)?> AdoptAsync(
        string url, string identity, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);

        string oldKey = KeyFor(url);

        if (!_pullRequests.TryGetValue(oldKey, out StoredReviewPullRequest? provisional) || provisional.Identity is not null)
        {
            return null;
        }

        string oldPath = FileFor(oldKey);

        _pullRequests.Remove(oldKey);

        if (_pullRequests.TryGetValue(identity, out StoredReviewPullRequest? held))
        {
            Fold(provisional, held);
        }
        else
        {
            held = provisional;
            held.Identity = identity;
            _pullRequests[identity] = held;
        }

        // The new file first: stopping between the two leaves both, and the next refresh folds them again.
        await WriteAsync(held, cancellationToken).ConfigureAwait(false);
        await Task.Run(() => File.Delete(oldPath), cancellationToken).ConfigureAwait(false);

        return (oldKey, held);
    }

    /// <exception cref="InvalidDataException">A file is not one this build can read.</exception>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        if (Directory.Exists(_folder))
        {
            foreach (string path in Directory.EnumerateFiles(_folder, "*.json"))
            {
                StoredReviewPullRequest pullRequest = Read(path, await AtomicFile.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));

                _pullRequests[pullRequest.Key] = pullRequest;
            }
        }

        _loaded = true;
    }

    /// <summary>Takes one thread line. Returns the pull request when the line changed what is kept, else null.</summary>
    /// <param name="identity">The ledger's key for the pull request, or null when the ledger does not hold the line's address.</param>
    public StoredReviewPullRequest? Apply(PullRequestThread thread, string? identity, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(thread);

        string url = PullRequestUrl.Normalise(thread.PullRequest.Url);
        StoredReviewPullRequest? pullRequest = identity is null ? Find(url) : FindByKey(identity);
        bool changed = false;

        if (pullRequest is null)
        {
            pullRequest = new StoredReviewPullRequest { Identity = identity, Url = url, FirstSeenUtc = now };
            _pullRequests[pullRequest.Key] = pullRequest;
            changed = true;
        }

        if (!pullRequest.Urls.Any(known => PullRequestUrl.Same(known, url)))
        {
            pullRequest.Urls.Add(url);
            changed = true;
        }

        if (pullRequest.Id != thread.PullRequest.Id || pullRequest.Title != thread.PullRequest.Title)
        {
            pullRequest.Id = thread.PullRequest.Id;
            pullRequest.Title = thread.PullRequest.Title;
            changed = true;
        }

        StoredReviewThread? stored = pullRequest.Threads.FirstOrDefault(known => known.ThreadId == thread.ThreadId);

        if (stored is null)
        {
            stored = new StoredReviewThread { ThreadId = thread.ThreadId, Status = thread.Status, FirstSeenUtc = now };
            pullRequest.Threads.Add(stored);
            changed = true;
        }
        else if (stored.Status != thread.Status)
        {
            stored.Status = thread.Status;
            stored.ResolvedSeenUtc = thread.Status == PullRequestThreadStatus.Resolved ? now : null;
            stored.Resolution.Clear();
            changed = true;
        }

        if (stored.File != thread.File || stored.Line != thread.Line || !Commits.Same(stored.Commit, thread.Commit))
        {
            stored.File = thread.File;
            stored.Line = thread.Line;
            stored.Commit = thread.Commit;
            changed = true;
        }

        changed |= MergeComments(stored, thread.Comments, now);

        if (changed)
        {
            pullRequest.LastChangedUtc = now;
        }

        return changed ? pullRequest : null;
    }

    public Task WriteAsync(StoredReviewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);

        string text = JsonSerializer.Serialize(new Stored(SchemaVersion, pullRequest), TheseusJson.Readable);
        string path = FileFor(pullRequest.Key);

        return Task.Run(() => AtomicFile.WriteAllText(path, text), cancellationToken);
    }

    public Task RemoveAsync(StoredReviewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);

        _pullRequests.Remove(pullRequest.Key);
        string path = FileFor(pullRequest.Key);

        return Task.Run(() => File.Delete(path), cancellationToken);
    }

    private static void Fold(StoredReviewPullRequest from, StoredReviewPullRequest into)
    {
        into.Urls = [.. into.Urls.Concat(from.Urls).Append(from.Url).Distinct(StringComparer.OrdinalIgnoreCase)];
        into.FirstSeenUtc = into.FirstSeenUtc < from.FirstSeenUtc ? into.FirstSeenUtc : from.FirstSeenUtc;
        into.LastChangedUtc = into.LastChangedUtc > from.LastChangedUtc ? into.LastChangedUtc : from.LastChangedUtc;

        foreach (StoredReviewThread thread in from.Threads)
        {
            if (into.Threads.FirstOrDefault(known => known.ThreadId == thread.ThreadId) is not { } held)
            {
                into.Threads.Add(thread);

                continue;
            }

            foreach ((string card, ReviewDecision decision) in thread.Resolution)
            {
                held.Resolution.TryAdd(card, decision);
            }

            foreach (StoredReviewComment comment in thread.Comments)
            {
                if (held.Comments.FirstOrDefault(known => known.Id == comment.Id) is not { } heldComment)
                {
                    held.Comments.Add(comment);

                    continue;
                }

                foreach ((string card, ReviewDecision decision) in comment.Decisions)
                {
                    heldComment.Decisions.TryAdd(card, decision);
                }
            }
        }
    }

    // The source sends the whole thread every time: comments are matched by id, keeping when each
    // was first seen and what was decided about it. A comment the host no longer lists is dropped.
    private static bool MergeComments(StoredReviewThread stored, IReadOnlyList<PullRequestComment> comments, DateTimeOffset now)
    {
        bool changed = stored.Comments.Count != comments.Count;
        List<StoredReviewComment> merged = [];

        foreach (PullRequestComment comment in comments)
        {
            StoredReviewComment? known = stored.Comments.FirstOrDefault(held => held.Id == comment.Id);

            if (known is null)
            {
                known = new StoredReviewComment { Id = comment.Id, FirstSeenUtc = now };
                changed = true;
            }

            if (known.Author != comment.Author || known.IsOwner != comment.IsOwner || known.AtUtc != comment.AtUtc || known.Text != comment.Text)
            {
                known.Author = comment.Author;
                known.IsOwner = comment.IsOwner;
                known.AtUtc = comment.AtUtc;
                known.Text = comment.Text;
                changed = true;
            }

            merged.Add(known);
        }

        if (!changed && !merged.SequenceEqual(stored.Comments))
        {
            changed = true;
        }

        stored.Comments = merged;

        return changed;
    }

    private static StoredReviewPullRequest Read(string path, string text)
    {
        Stored? stored;

        try
        {
            stored = JsonSerializer.Deserialize<Stored>(text, TheseusJson.Readable);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The review threads file {path} is not valid: {exception.Message} Move it aside to start it again.", exception);
        }

        if (stored?.PullRequest is not { } pullRequest || stored.SchemaVersion != SchemaVersion)
        {
            throw new InvalidDataException(
                $"The review threads file {path} has schemaVersion {stored?.SchemaVersion.ToString() ?? "missing"}; this build reads version {SchemaVersion}. Move it aside to start it again.");
        }

        // The serialiser builds case-sensitive dictionaries; card keys compare without case everywhere else.
        foreach (StoredReviewThread thread in pullRequest.Threads)
        {
            thread.Resolution = new Dictionary<string, ReviewDecision>(thread.Resolution, StringComparer.OrdinalIgnoreCase);

            foreach (StoredReviewComment comment in thread.Comments)
            {
                comment.Decisions = new Dictionary<string, ReviewDecision>(comment.Decisions, StringComparer.OrdinalIgnoreCase);
            }
        }

        return pullRequest;
    }

    private sealed record Stored(int SchemaVersion, StoredReviewPullRequest? PullRequest);
}
