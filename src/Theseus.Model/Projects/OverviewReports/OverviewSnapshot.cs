using System.Text.Json;

namespace Theseus.Model.Projects;

/// <summary>
/// The records a session's overview prose rests on, as they stood when it was written: each objective's state, each
/// decision row and each repo row. Compared with the records now, it says what has moved since.
/// </summary>
/// <param name="Objectives">Each objective's state, by its number.</param>
/// <param name="Decisions">Each decision row, as written.</param>
/// <param name="Repos">Each repo row, as written.</param>
public sealed record OverviewSnapshot(
    IReadOnlyDictionary<string, string> Objectives,
    IReadOnlyList<string> Decisions,
    IReadOnlyList<string> Repos)
{
    /// <summary>How a snapshot is written and read.</summary>
    public static JsonSerializerOptions Options { get; } = new() { WriteIndented = true };

    /// <summary>The snapshot as JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>What has moved between this snapshot and a later one, as a phrase; empty when nothing has.</summary>
    public string MovedSince(OverviewSnapshot now)
    {
        ArgumentNullException.ThrowIfNull(now);

        int changed = now.Objectives.Count(pair => !Objectives.TryGetValue(pair.Key, out string? was) || was != pair.Value)
                      + Objectives.Keys.Count(number => !now.Objectives.ContainsKey(number));
        int added = now.Decisions.Except(Decisions, StringComparer.Ordinal).Count();
        int gone = Decisions.Except(now.Decisions, StringComparer.Ordinal).Count();
        int repos = now.Repos.Except(Repos, StringComparer.Ordinal).Count() + Repos.Except(now.Repos, StringComparer.Ordinal).Count();
        List<string> moved = [];
        Add(moved, changed, "objective changed state", "objectives changed state");
        Add(moved, added, "decision was added", "decisions were added");
        Add(moved, gone, "decision was changed or removed", "decisions were changed or removed");
        Add(moved, repos, "repo row changed", "repo rows changed");

        return moved.Count switch
        {
            0 => string.Empty,
            1 => moved[0],
            _ => $"{string.Join(", ", moved.Take(moved.Count - 1))} and {moved[^1]}",
        };
    }

    private static void Add(List<string> moved, int count, string one, string many)
    {
        if (count > 0)
        {
            moved.Add(count == 1 ? $"1 {one}" : $"{count} {many}");
        }
    }
}
