namespace Theseus.Model.Persistence;

/// <summary>
/// The files in Theseus's data folder, each claimed by exactly one store. Two stores over one file each keep their own
/// copy, and the second save throws away the first's change, which is how run-ledger lines were lost. A second claim is
/// refused, so a composition that builds two fails the moment it is built.
/// </summary>
public sealed class DataFiles
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _claimed = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IDeferredWrite> _deferred = [];

    /// <summary>Over the data folder.</summary>
    public DataFiles(string directory) => Directory = directory;

    /// <summary>The data folder.</summary>
    public string Directory { get; }

    /// <summary>The names claimed so far.</summary>
    public IReadOnlyCollection<string> Claimed
    {
        get
        {
            lock (_gate)
            {
                return [.. _claimed];
            }
        }
    }

    /// <summary>The full path of a file in the data folder, for the one store that keeps it.</summary>
    /// <exception cref="InvalidOperationException">When another store has claimed it already.</exception>
    public string Claim(string name)
    {
        lock (_gate)
        {
            if (!_claimed.Add(name))
            {
                throw new InvalidOperationException(
                    $"{name} is kept by a store already; share that store instead of building a second over the same file.");
            }
        }

        return Path.Combine(Directory, name);
    }

    /// <summary>Remembers a store whose changes may wait, so <see cref="FlushDeferred"/> writes them.</summary>
    public void Defer(IDeferredWrite store)
    {
        ArgumentNullException.ThrowIfNull(store);

        lock (_gate)
        {
            _deferred.Add(store);
        }
    }

    /// <summary>Writes every change still waiting, synchronously: when Windows ends the session and when the window closes.</summary>
    public void FlushDeferred()
    {
        IDeferredWrite[] deferred;

        lock (_gate)
        {
            deferred = [.. _deferred];
        }

        foreach (IDeferredWrite store in deferred)
        {
            store.Flush();
        }
    }
}
