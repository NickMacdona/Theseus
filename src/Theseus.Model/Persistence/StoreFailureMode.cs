namespace Theseus.Model.Persistence;

/// <summary>How a store opens when its file is there but cannot be read (Nigel, 2026-12-01).</summary>
public enum StoreFailureMode
{
    /// <summary>Opens empty and refuses every write, so the file is never overwritten.</summary>
    ReadOnly,

    /// <summary>Uses its defaults in memory and refuses every write: preferences.</summary>
    Defaults,

    /// <summary>
    /// Opens in its safest state and goes on writing, because the store itself says what that state is: locks are each
    /// held by "unknown" until the owner releases them.
    /// </summary>
    FailClosed,
}
