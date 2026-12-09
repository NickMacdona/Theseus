namespace Theseus.Core.Locks;

/// <summary>The card holding a lock. The title is the one it had when it took the lock.</summary>
public sealed record LockHolder(string CardKey, string CardTitle, string? SessionId, DateTimeOffset SinceUtc);

public sealed record LockWaiter(string CardKey, string CardTitle, DateTimeOffset AskedUtc);

/// <summary>A card as a lock operation names it.</summary>
public sealed record LockCard(string Key, string Title)
{
    public static bool SameKey(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One lock: free, or held by one card, with the cards waiting for it in the order they asked.</summary>
public sealed record LockState(string Name, LockHolder? Holder, IReadOnlyList<LockWaiter> Waiting)
{
    public static LockState Free(string name) => new(name, null, []);

    public bool IsHeldBy(string cardKey) => Holder is { } holder && LockCard.SameKey(holder.CardKey, cardKey);

    /// <summary>The card's place in the waiting list, counted from 1, or 0 when it is not waiting.</summary>
    public int PositionOf(string cardKey)
    {
        for (int index = 0; index < Waiting.Count; index++)
        {
            if (LockCard.SameKey(Waiting[index].CardKey, cardKey))
            {
                return index + 1;
            }
        }

        return 0;
    }
}

/// <summary>A lock file that is missing, unreadable or not in the expected shape.</summary>
public sealed class LockFileException(string path, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Path { get; } = path;
}
