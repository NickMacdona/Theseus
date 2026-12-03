namespace Theseus.Model.Duties;

/// <summary>
/// Why the overnight queue passes over each card, remembered between looks so the log says it once, when it changes,
/// rather than every half minute. A queue that resumes nothing would otherwise say nothing, and nobody could tell an
/// idle night from a queue that is off or a card it can never wake.
/// </summary>
public sealed class QueueReasons
{
    private readonly Dictionary<string, string> _last = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The cards whose reason changed since the last look, with the new reason.</summary>
    /// <param name="now">Each card the queue looked at, with why it passed it over, or null when it resumes it.</param>
    public IReadOnlyList<(string Card, string Reason)> Changed(IReadOnlyList<(string Card, string? Reason)> now)
    {
        ArgumentNullException.ThrowIfNull(now);

        List<(string Card, string Reason)> changed = new List<(string Card, string Reason)>();

        foreach ((string? card, string? reason) in now)
        {
            string said = reason ?? "resumed";

            if (!_last.TryGetValue(card, out string? before) || !string.Equals(before, said, StringComparison.Ordinal))
            {
                _last[card] = said;
                changed.Add((card, said));
            }
        }

        foreach (string? gone in _last.Keys.Where(card => !now.Any(each => string.Equals(each.Card, card, StringComparison.OrdinalIgnoreCase))).ToList())
        {
            _last.Remove(gone);
        }

        return changed;
    }
}
