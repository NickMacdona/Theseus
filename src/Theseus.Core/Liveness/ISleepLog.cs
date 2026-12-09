namespace Theseus.Core.Liveness;

/// <summary>
/// When the machine slept, a shared service: <c>registry.Service&lt;ISleepLog&gt;()</c>. Backed by
/// <c>&lt;power directory&gt;/sleep.jsonl</c>: one line per completed sleep,
/// <c>{"start":"&lt;ISO 8601 UTC&gt;","end":"&lt;ISO 8601 UTC&gt;"}</c> plus optional properties. The file is
/// read once; later answers come from memory, so every reader and the one writer go through this.
/// </summary>
public interface ISleepLog
{
    /// <summary>Every recorded sleep that overlaps the range, oldest first.</summary>
    /// <exception cref="InvalidDataException">The file has a line that cannot be read; the message names the file and line.</exception>
    Task<IReadOnlyList<SleepInterval>> OverlappingAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>The span between the two instants less every part of it the machine spent asleep. Zero when <paramref name="toUtc"/> is not later.</summary>
    /// <exception cref="InvalidDataException">The file has a line that cannot be read.</exception>
    Task<TimeSpan> AwakeBetweenAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Appends the sleep, unless it overlaps one already recorded, which is the same sleep reported twice.</summary>
    /// <returns>True when it was appended.</returns>
    Task<bool> RecordAsync(SleepInterval sleep, CancellationToken cancellationToken);
}
