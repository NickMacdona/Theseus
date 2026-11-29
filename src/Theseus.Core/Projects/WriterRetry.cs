using Theseus.Core.Domain;
using Theseus.Core.Running;

namespace Theseus.Core.Projects;

/// <summary>
/// How often Theseus starts a project's scenario writer by itself for the same built work, counted from the writer's own
/// runs, so a restart neither forgets nor repeats them: once, then once more in a fresh session, then it asks the owner one
/// plain question (Nigel, 2026-11-28: "how do we make it happen automatically?"). Until then a writer that wrote nothing
/// left its work at "Built, not yet checked" with nothing said and nothing to press.
/// </summary>
public static class WriterRetry
{
    /// <summary>The runs for the same work after which Theseus stops starting the writer and asks.</summary>
    public const int Tries = 2;

    /// <summary>The writer's ended runs that were started for any of this work, which still no scenario names.</summary>
    /// <param name="runs">The run ledger.</param>
    /// <param name="writer">The writer's card key.</param>
    /// <param name="unnamed">The built work no scenario names yet, by slug.</param>
    public static int Fruitless(IEnumerable<RunRecord> runs, string writer, IReadOnlyCollection<string> unnamed)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(unnamed);

        return runs.Count(run => !run.IsHandoffRun && string.Equals(run.Workstream, writer, StringComparison.OrdinalIgnoreCase)
                                 && run.ForWork?.Any(slug => unnamed.Contains(slug, StringComparer.OrdinalIgnoreCase)) == true);
    }

    /// <summary>Whether Theseus may start the writer again by itself for this work.</summary>
    public static bool MayStart(int fruitless) => fruitless < Tries;

    /// <summary>The one question Theseus asks once the writer has had its tries, with Run it again and Open its card.</summary>
    /// <param name="project">The project's title.</param>
    /// <param name="writer">The writer.</param>
    /// <param name="pieces">The built work it wrote nothing for.</param>
    /// <param name="fruitless">How many of its runs were for that work.</param>
    public static WaitItem Question(string project, Workstream writer, IReadOnlyList<PieceOfWork> pieces, int fruitless)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(pieces);

        var times = fruitless == Tries ? "twice" : $"{fruitless} times";
        var works = string.Join(", ", pieces.Select(piece => piece.Title));

        return new WaitItem(WaitKind.WriterWroteNothing,
            $"The session that writes the independent test cases for {project} ran {times} and wrote nothing for {works}. Run it again, or look at it?",
            [.. pieces.Select(piece => piece.Name)])
        {
            CardKey = writer.Key,
        };
    }
}
