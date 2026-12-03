namespace Theseus.Model.Primitives;

/// <summary>What a patch of a Claude Code file did.</summary>
/// <param name="Kind">Whether it was written, needed nothing, could not be made safely, or failed.</param>
/// <param name="Problem">Why it failed, only when it did.</param>
public sealed record ClaudePatchOutcome(ClaudePatchKind Kind, string? Problem)
{
    /// <summary>The file was changed.</summary>
    public static ClaudePatchOutcome Written { get; } = new(ClaudePatchKind.Written, null);

    /// <summary>The file already said what the patch would set, so it was left alone.</summary>
    public static ClaudePatchOutcome Unchanged { get; } = new(ClaudePatchKind.Unchanged, null);

    /// <summary>The file does not read as something the patch can change without losing anything.</summary>
    public static ClaudePatchOutcome NotEditable { get; } = new(ClaudePatchKind.NotEditable, null);
}
