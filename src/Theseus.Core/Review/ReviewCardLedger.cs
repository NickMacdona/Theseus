using System.Text.Json;
using Theseus.Core.Cards;
using Theseus.Core.Transcripts;

namespace Theseus.Core.Review;

public sealed record EchoFingerprint(string Key, DateTimeOffset AtUtc);

/// <param name="Fingerprints">What the card's sessions recently sent, oldest first.</param>
/// <param name="WatchedSince">When the board first saw the card watching each pull request, by <see cref="ReviewThreadStore.KeyFor"/>.</param>
public sealed record ReviewCardData(IReadOnlyList<EchoFingerprint>? Fingerprints, IReadOnlyDictionary<string, DateTimeOffset>? WatchedSince);

/// <summary>
/// What the review feature keeps per card, in the card's <c>review</c> section: when the card began
/// watching each pull request, and the fingerprints (<see cref="EchoFingerprints"/>) of what the
/// card's sessions and their sub-agents put in their tool calls, so a review comment that is one of
/// their own replies coming back can be recognised. Fingerprints are bounded by a time window and a
/// count. A transcript line read twice adds nothing new.
/// </summary>
public sealed class ReviewCardLedger : ITranscriptObserver
{
    public const string Section = "review";

    /// <summary>Enough for every pull request of several long pieces of work.</summary>
    public const int MaxWatched = 500;

    private static readonly JsonDocumentOptions LineOptions = new() { MaxDepth = 512 };

    private readonly ICardDataStore _data;
    private readonly Func<string, string?> _cardOfSession;
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeSpan _window;
    private readonly int _max;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CardState> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _sessionCards = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="cardOfSession">The card a session belongs to, or null when the board does not know it.</param>
    public ReviewCardLedger(ICardDataStore data, Func<string, string?> cardOfSession, Func<DateTimeOffset> now, TimeSpan window, int max)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(cardOfSession);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(max, 0);

        _data = data;
        _cardOfSession = cardOfSession;
        _now = now;
        _window = window;
        _max = max;
    }

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lines);

        string? card = null;

        foreach (TranscriptLine line in lines)
        {
            if (line.ToolCalls.Count == 0 || (card ??= CardOf(source.SessionId)) is not { } owner)
            {
                continue;
            }

            IReadOnlySet<string> found = Inputs(line.Text);

            if (found.Count > 0)
            {
                Remember(owner, found, line.TimestampUtc ?? _now());
            }
        }
    }

    /// <summary>Adds fingerprints for a card as if one of its sessions had sent them at that time.</summary>
    public void Remember(string cardKey, IEnumerable<string> fingerprints, DateTimeOffset atUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);
        ArgumentNullException.ThrowIfNull(fingerprints);

        lock (_gate)
        {
            CardState state = StateOf(cardKey);

            foreach (string fingerprint in fingerprints)
            {
                if (!state.Prints.TryGetValue(fingerprint, out DateTimeOffset held) || held < atUtc)
                {
                    state.Prints[fingerprint] = atUtc;
                    state.Dirty = true;
                }
            }
        }
    }

    /// <summary>Reads what is stored for each card not read yet, adding to what was seen since start.</summary>
    /// <exception cref="CardDataException">A card's file cannot be read.</exception>
    public async Task LoadAsync(IEnumerable<string> cardKeys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cardKeys);

        foreach (string cardKey in cardKeys)
        {
            lock (_gate)
            {
                if (StateOf(cardKey).Loaded)
                {
                    continue;
                }
            }

            ReviewCardData? stored = await _data.ReadAsync<ReviewCardData>(cardKey, Section, cancellationToken).ConfigureAwait(false);

            lock (_gate)
            {
                CardState state = StateOf(cardKey);

                if (state.Loaded)
                {
                    continue;
                }

                foreach (EchoFingerprint fingerprint in stored?.Fingerprints ?? [])
                {
                    if (!state.Prints.TryGetValue(fingerprint.Key, out DateTimeOffset held) || held < fingerprint.AtUtc)
                    {
                        state.Prints[fingerprint.Key] = fingerprint.AtUtc;
                    }
                }

                foreach ((string pullRequest, DateTimeOffset since) in stored?.WatchedSince ?? new Dictionary<string, DateTimeOffset>())
                {
                    state.Watched.TryAdd(pullRequest, since);
                }

                state.Loaded = true;
            }
        }
    }

    /// <summary>
    /// Records that a card watches these pull requests, keeping the first time it was seen doing so.
    /// Call after <see cref="LoadAsync"/> for the card.
    /// </summary>
    public void Watching(string cardKey, IEnumerable<string> pullRequestKeys, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pullRequestKeys);

        lock (_gate)
        {
            CardState state = StateOf(cardKey);

            foreach (string key in pullRequestKeys)
            {
                if (state.Watched.TryAdd(key, now))
                {
                    state.Dirty = true;
                }
            }
        }
    }

    /// <summary>When the card was first seen watching the pull request, or null when it never was.</summary>
    public DateTimeOffset? WatchedSince(string cardKey, string pullRequestKey)
    {
        lock (_gate)
        {
            return _cards.TryGetValue(cardKey, out CardState? state) && state.Watched.TryGetValue(pullRequestKey, out DateTimeOffset since)
                ? since
                : null;
        }
    }

    /// <summary>
    /// The card whose sessions sent a text with this fingerprint within the window, trying
    /// <paramref name="preferred"/> first; null when none did or the text has no fingerprint.
    /// </summary>
    public string? SenderOf(string text, string preferred)
    {
        if (EchoFingerprints.Of(text) is not { } fingerprint)
        {
            return null;
        }

        DateTimeOffset since = _now() - _window;

        lock (_gate)
        {
            if (_cards.TryGetValue(preferred, out CardState? own) && own.Holds(fingerprint, since))
            {
                return preferred;
            }

            foreach ((string card, CardState state) in _cards)
            {
                if (state.Holds(fingerprint, since))
                {
                    return card;
                }
            }
        }

        return null;
    }

    /// <summary>Writes each read card whose state changed, dropping fingerprints past the window or over the cap.</summary>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        List<(string Card, ReviewCardData Data)> writes = [];
        DateTimeOffset since = _now() - _window;

        lock (_gate)
        {
            foreach ((string card, CardState state) in _cards)
            {
                if (!state.Loaded || !state.Dirty)
                {
                    continue;
                }

                List<EchoFingerprint> kept =
                [
                    .. state.Prints
                        .Where(pair => pair.Value >= since)
                        .OrderBy(pair => pair.Value)
                        .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                        .TakeLast(_max)
                        .Select(pair => new EchoFingerprint(pair.Key, pair.Value)),
                ];

                state.Prints = kept.ToDictionary(fingerprint => fingerprint.Key, fingerprint => fingerprint.AtUtc, StringComparer.Ordinal);
                state.Watched = state.Watched
                    .OrderBy(pair => pair.Value)
                    .TakeLast(MaxWatched)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                state.Dirty = false;
                writes.Add((card, new ReviewCardData(kept, new Dictionary<string, DateTimeOffset>(state.Watched))));
            }
        }

        foreach ((string card, ReviewCardData data) in writes)
        {
            await _data.WriteAsync(card, Section, data, cancellationToken).ConfigureAwait(false);
        }
    }

    public IReadOnlyCollection<string> Fingerprints(string cardKey)
    {
        lock (_gate)
        {
            return _cards.TryGetValue(cardKey, out CardState? state) ? [.. state.Prints.Keys] : [];
        }
    }

    private static IReadOnlySet<string> Inputs(string line)
    {
        HashSet<string> found = new(StringComparer.Ordinal);

        using JsonDocument document = JsonDocument.Parse(line, LineOptions);

        if (!document.RootElement.TryGetProperty("message", out JsonElement message)
            || message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("content", out JsonElement content)
            || content.ValueKind != JsonValueKind.Array)
        {
            return found;
        }

        foreach (JsonElement block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object
                && block.TryGetProperty("type", out JsonElement type)
                && type.ValueKind == JsonValueKind.String
                && type.GetString() == "tool_use"
                && block.TryGetProperty("input", out JsonElement input))
            {
                found.UnionWith(EchoFingerprints.FromToolInput(input));
            }
        }

        return found;
    }

    private string? CardOf(string sessionId)
    {
        lock (_gate)
        {
            if (_sessionCards.TryGetValue(sessionId, out string? known))
            {
                return known;
            }
        }

        string? card = _cardOfSession(sessionId);

        if (card is not null)
        {
            lock (_gate)
            {
                _sessionCards[sessionId] = card;
            }
        }

        return card;
    }

    private CardState StateOf(string cardKey)
    {
        if (!_cards.TryGetValue(cardKey, out CardState? state))
        {
            state = new CardState();
            _cards[cardKey] = state;
        }

        return state;
    }

    private sealed class CardState
    {
        public Dictionary<string, DateTimeOffset> Prints { get; set; } = new(StringComparer.Ordinal);

        public Dictionary<string, DateTimeOffset> Watched { get; set; } = new(StringComparer.Ordinal);

        public bool Loaded { get; set; }

        public bool Dirty { get; set; }

        public bool Holds(string fingerprint, DateTimeOffset since) =>
            Prints.TryGetValue(fingerprint, out DateTimeOffset at) && at >= since;
    }
}
