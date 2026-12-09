using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Theseus.Core.Events;
using Theseus.Core.Persistence;

namespace Theseus.Core.Review;

/// <summary>
/// The review threads the event sources reported, one file per pull request under
/// <c>&lt;data&gt;/review/pull-requests/</c>, with what was decided for each card about each
/// comment. Not safe for concurrent use: <see cref="ReviewService"/> holds the only instance and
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
        _pullRequests.TryGetValue(KeyFor(url), out StoredReviewPullRequest? found) ? found : null;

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
    public StoredReviewPullRequest? Apply(PullRequestThread thread, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(thread);

        string key = KeyFor(thread.PullRequest.Url);
        bool changed = false;

        if (!_pullRequests.TryGetValue(key, out StoredReviewPullRequest? pullRequest))
        {
            pullRequest = new StoredReviewPullRequest { Url = PullRequestUrl.Normalise(thread.PullRequest.Url), FirstSeenUtc = now };
            _pullRequests[key] = pullRequest;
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
