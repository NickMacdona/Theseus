namespace Theseus.Model.Reporting;

/// <summary>
/// One thing a card did, before it is placed under an item. A movement with a time is in the span and makes the card
/// listed; one without (a pull request recorded earlier, the Now and objective lines) only goes where the card moved.
/// </summary>
/// <param name="At">When, or null for a line that says where things stand rather than what moved.</param>
/// <param name="Line">The line.</param>
/// <param name="Target">The item it belongs to, when the record says (a pull request, a start_work issue); else null.</param>
internal sealed record StandupMovement(DateTimeOffset? At, StandupLine Line, string? Target = null);
