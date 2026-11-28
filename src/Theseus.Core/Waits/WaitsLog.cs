using System.Collections.Concurrent;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Waits;

/// <summary>
/// What a wait that cannot be asked plainly is logged as (1.6b): a wait with no possible answer is a bug, said once per
/// run so a view rebuilt every few seconds does not repeat it.
/// </summary>
public static class WaitsLog
{
    /// <summary>How an answer to a criterion's ask starts in the Decisions table, so the same question is not set again.</summary>
    public const string AnsweredPrefix = "Answered: ";

    private static readonly ConcurrentDictionary<string, byte> Said = new(StringComparer.Ordinal);

    /// <summary>Logs it as a warning, the first time only.</summary>
    public static void Once(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (Said.TryAdd(message, 0))
        {
            TheseusLog.Warning("Waits: {Message}", message);
        }
    }
}
