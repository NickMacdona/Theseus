using Theseus.Model.Domain;
using Theseus.Model.Running;

namespace Theseus.Model.Projects;

/// <summary>
/// How often Theseus starts a project's scenario writer by itself for the same built work, counted for each piece from the
/// writer's own runs, so a restart neither forgets nor repeats them: once, then once more in a fresh session, then it asks
/// the owner one plain question (Nigel, 2026-11-28: "how do we make it happen automatically?"). Until then a writer that
/// wrote nothing left its work at "Built, not yet checked" with nothing said and nothing to press. Work built since has
/// tries of its own, so one piece that defeats the writer never holds up the next.
/// </summary>
public static class WriterRetry
{
    /// <summary>The runs for a piece after which Theseus stops starting the writer for it, and asks.</summary>
    public const int Tries = 2;

    /// <summary>For each piece no scenario names yet, the writer's ended runs that were started for it.</summary>
    /// <param name="runs">The run ledger.</param>
    /// <param name="writer">The writer's card key.</param>
    /// <param name="unnamed">The built work no scenario names yet, by slug.</param>
    public static IReadOnlyDictionary<string, int> Fruitless(IEnumerable<RunRecord> runs, string writer, IReadOnlyCollection<string> unnamed)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(unnamed);

        var mine = runs.Where(run => !run.IsHandoffRun && run.ForWork is { Count: > 0 }
                                     && string.Equals(run.Workstream, writer, StringComparison.OrdinalIgnoreCase)).ToList();

        return unnamed.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(slug => slug,
            slug => mine.Count(run => run.ForWork!.Contains(slug, StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether Theseus may start the writer again by itself: some piece has had fewer than its tries.</summary>
    public static bool MayStart(IReadOnlyDictionary<string, int> fruitless)
    {
        ArgumentNullException.ThrowIfNull(fruitless);

        return fruitless.Values.Any(count => count < Tries);
    }

    /// <summary>The pieces that have had their tries.</summary>
    public static IReadOnlyList<string> Spent(IReadOnlyDictionary<string, int> fruitless)
    {
        ArgumentNullException.ThrowIfNull(fruitless);

        return [.. fruitless.Where(pair => pair.Value >= Tries).Select(pair => pair.Key)];
    }

    /// <summary>A key that changes with every run counted, so each ended run lets the next start be tried, with no restart.</summary>
    public static string Key(IReadOnlyDictionary<string, int> fruitless)
    {
        ArgumentNullException.ThrowIfNull(fruitless);

        return string.Join(",", fruitless.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(pair => $"{pair.Key}={pair.Value}"));
    }

    /// <summary>The one question Theseus asks once the writer has had its tries, with Run it again and Open its card.</summary>
    /// <param name="project">The project's title.</param>
    /// <param name="writer">The writer.</param>
    /// <param name="pieces">The built work it wrote nothing for, each having had its tries.</param>
    /// <param name="runs">The fewest runs any of them had, which the line says.</param>
    public static WaitItem Question(string project, Workstream writer, IReadOnlyList<PieceOfWork> pieces, int runs)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(pieces);

        var times = runs == Tries ? "twice" : $"{runs} times";
        var works = string.Join(", ", pieces.Select(piece => piece.Title));

        return new WaitItem(WaitKind.WriterWroteNothing,
            $"The session that writes the independent test cases for {project} ran {times} and wrote nothing for {works}. Run it again, or look at it?",
            [.. pieces.Select(piece => piece.Name)])
        {
            CardKey = writer.Key,
        };
    }
}
