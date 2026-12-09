namespace Theseus.Core.Locks;

/// <summary>
/// The lock feature's files under the data folder. The guard hook runs in another process and
/// finds them from <c>THESEUS_DATA</c>, so both sides derive them from the data folder alone.
/// </summary>
public sealed record LockPaths(string Folder)
{
    public static LockPaths In(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        return new LockPaths(Path.Combine(dataDirectory, "locks"));
    }

    /// <summary>The names and command patterns of the loaded pack's locks, written by the board for the guard.</summary>
    public string DefinitionsFile => Path.Combine(Folder, "definitions.json");

    public string StateFile => Path.Combine(Folder, "state.json");

    /// <summary>Held open exclusively while the state is read, changed and written.</summary>
    public string StateGateFile => Path.Combine(Folder, "state.lock");
}
