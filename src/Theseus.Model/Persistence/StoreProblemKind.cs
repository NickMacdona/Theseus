namespace Theseus.Model.Persistence;

/// <summary>What went wrong with a store's file.</summary>
public enum StoreProblemKind
{
    /// <summary>The file could not be read when the store opened.</summary>
    Unreadable,

    /// <summary>A save was attempted and failed.</summary>
    WriteFailed,
}
