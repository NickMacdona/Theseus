using Theseus.Core.Locks;

namespace Theseus.Core.Walk;

/// <summary>Every sentence the stage feature says to a session or writes in a card's log. Each is a fact.</summary>
public static class WalkText
{
    public const string NotInStage = "This card is not in a pack stage, so it has no pass to record cases in.";

    public static string Entered(string stage, IReadOnlyList<string> parts) => $"Stage {stage} holds locks: {string.Join("; ", parts)}.";

    public static string Claimed(string stage, IReadOnlyList<string> parts) => $"Claimed the locks of stage {stage}: {string.Join("; ", parts)}.";

    public static string Left(string stage, IReadOnlyList<string> parts) => $"Left stage {stage}: {string.Join("; ", parts)}.";

    public static string NowHeld(string name) => $"{name} is now held by this card";

    public static string AlreadyHeld(string name) => $"{name} was already held by this card";

    public static string StaysHeld(string name, string? fromStage) =>
        fromStage is null ? $"{name} stays held by this card" : $"{name} stays held by this card from stage {fromStage}";

    public static string Waiting(string name, LockHolder holder, int position) =>
        $"{name} is held by {LockText.Card(holder.CardKey, holder.CardTitle)}, this card is number {position} in its waiting list";

    public static string AlreadyWaiting(string name, LockHolder? holder, int position) => holder is null
        ? $"this card was already number {position} in the waiting list of {name}"
        : $"{name} is held by {LockText.Card(holder.CardKey, holder.CardTitle)}, this card was already number {position} in its waiting list";

    public static string NotClaimed(string name, string refusal) => $"{name} could not be claimed ({refusal})";

    public static string Released(string name) => $"lock {name} released";

    public static string LeftWaitingList(string name) => $"left the waiting list of lock {name}";

    public static string KeptForStage(string name, string stage) => $"lock {name} kept for stage {stage}";

    public static string KeptUnclaimed(string name) => $"lock {name} kept, as this stage did not claim it";

    public static string NoLongerHeld(string name) => $"lock {name} was no longer held by this card, so there was nothing to release";

    public const string NothingClaimed = "no locks were claimed for this stage, so none were released";

    public static string LogClaimed(string stage, string name) => $"Stage {stage} claimed lock {name}";

    public static string LogWaiting(string stage, string name, int position) => $"Stage {stage} put this card in the waiting list of lock {name} as number {position}";

    public static string LogReleased(string stage, string name) => $"Leaving stage {stage} released lock {name}";

    public static string LogLeftWaitingList(string stage, string name) => $"Leaving stage {stage} took this card off the waiting list of lock {name}";
}
