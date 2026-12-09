using Theseus.Core.Domain;

namespace Theseus.Core.Streams;

/// <summary>What git last said about one worktree.</summary>
/// <param name="Exists">Whether the folder is there.</param>
/// <param name="Branch">The branch checked out, or null when detached, missing or not known.</param>
/// <param name="Status">Null when not known: git timed out or failed.</param>
/// <param name="Unknown">Why the state is not known, when it is not.</param>
public sealed record WorktreeState(
    string Path,
    bool Exists,
    string? Branch,
    WorktreeStatus? Status,
    AheadBehind? AheadBehind,
    string? Unknown)
{
    public static WorktreeState Missing(string path) => new(path, false, null, null, null, null);

    public bool IsKnown => Unknown is null;

    public string Describe()
    {
        if (!Exists)
        {
            return "not made";
        }

        if (Unknown is not null)
        {
            return Branch is null ? $"unknown ({Unknown})" : $"on {Branch}, state unknown ({Unknown})";
        }

        string upstream = AheadBehind is { } counts ? counts.ToString() : "no upstream";

        return $"on {Branch ?? "a detached head"}, {Status}, {upstream}";
    }
}

/// <summary>
/// The feature's memory between refreshes: every card's stream as last read or written, the board's
/// cards as of the last refresh, and what git last said about each worktree. Read on the UI thread by
/// the launch contributor and the views, written from gathers and from the feature's own actions.
/// </summary>
public sealed class StreamBook
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CardStream> _streams = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WorktreeState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _problems = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Workstream> _cards = [];
    private bool _loaded;
    private int _version;

    /// <summary>Whether every card's stream has been read at least once.</summary>
    public bool Loaded
    {
        get
        {
            lock (_gate)
            {
                return _loaded;
            }
        }
    }

    /// <summary>Changes whenever a stream, a state or a problem changes.</summary>
    public int Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    public IReadOnlyList<Workstream> Cards
    {
        get
        {
            lock (_gate)
            {
                return _cards;
            }
        }
    }

    public void SetCards(IReadOnlyList<Workstream> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);

        lock (_gate)
        {
            _cards = cards;
        }
    }

    public Workstream? Card(string key)
    {
        lock (_gate)
        {
            return _cards.FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void SetStreams(IReadOnlyDictionary<string, CardStream> streams)
    {
        ArgumentNullException.ThrowIfNull(streams);

        lock (_gate)
        {
            _streams.Clear();

            foreach (KeyValuePair<string, CardStream> stream in streams)
            {
                _streams[stream.Key] = stream.Value;
            }

            _loaded = true;
            _version++;
        }
    }

    public void PutStream(string cardKey, CardStream stream)
    {
        lock (_gate)
        {
            _streams[cardKey] = stream;
            _version++;
        }
    }

    public CardStream? Stream(string cardKey)
    {
        lock (_gate)
        {
            return _streams.GetValueOrDefault(cardKey);
        }
    }

    public IReadOnlyDictionary<string, CardStream> Streams
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<string, CardStream>(_streams, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>The cards other than <paramref name="exceptCardKey"/> whose stream lists this worktree.</summary>
    public IReadOnlyList<string> OthersListing(string worktree, string? exceptCardKey)
    {
        lock (_gate)
        {
            return [.. _streams
                .Where(stream => !string.Equals(stream.Key, exceptCardKey, StringComparison.OrdinalIgnoreCase) && stream.Value.Lists(worktree))
                .Select(stream => stream.Key)
                .Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>
    /// Records a state. One that is not known keeps the branch last seen, so a slow repository does
    /// not make a card look as if its worktree had gone.
    /// </summary>
    public void PutState(WorktreeState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        state = state with { Path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(state.Path)) };

        lock (_gate)
        {
            if (!state.IsKnown && _states.TryGetValue(state.Path, out WorktreeState? previous) && previous.Exists)
            {
                state = state with { Exists = true, Branch = state.Branch ?? previous.Branch };
            }

            if (!_states.TryGetValue(state.Path, out WorktreeState? current) || current != state)
            {
                _states[state.Path] = state;
                _version++;
            }
        }
    }

    public WorktreeState? State(string worktree)
    {
        lock (_gate)
        {
            return _states.GetValueOrDefault(Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktree)));
        }
    }

    public void SetProblem(string cardKey, string? problem)
    {
        lock (_gate)
        {
            if (problem is null ? _problems.Remove(cardKey) : !_problems.TryGetValue(cardKey, out string? old) || old != problem)
            {
                if (problem is not null)
                {
                    _problems[cardKey] = problem;
                }

                _version++;
            }
        }
    }

    public string? Problem(string cardKey)
    {
        lock (_gate)
        {
            return _problems.GetValueOrDefault(cardKey);
        }
    }
}
