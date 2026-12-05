namespace Theseus.Model.Domain;

/// <summary>What a card event records. A line written before events had kinds reads as <see cref="Legacy"/>.</summary>
public enum CardEventKind
{
    Legacy,
    Created,
    Started,
    Stopped,
    Paused,
    Resumed,
    HandedIn,
    Answered,
    Duty,
    AskedToEnd,
    ToldToCarryOn,
    BreakerTripped,
    BreakerReset,
}
