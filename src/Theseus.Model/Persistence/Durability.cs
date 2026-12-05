namespace Theseus.Model.Persistence;

/// <summary>When a document's change reaches its file.</summary>
public enum Durability
{
    /// <summary>Written before the save returns, and the caller is told whether it was.</summary>
    Durable,

    /// <summary>
    /// Coalesced for at most half a second, and written at once when Theseus closes: for layout only, where a burst of
    /// changes such as a window being dragged is worth one write, not one each.
    /// </summary>
    Deferred,
}
