namespace Theseus.Model.Primitives;

/// <summary>What a patch of a Claude Code file did.</summary>
public enum ClaudePatchKind
{
    /// <summary>The file was changed.</summary>
    Written,

    /// <summary>The file already said what the patch would set.</summary>
    Unchanged,

    /// <summary>The file does not read as something the patch can change without losing anything.</summary>
    NotEditable,

    /// <summary>The file could not be read or written.</summary>
    Failed,
}
