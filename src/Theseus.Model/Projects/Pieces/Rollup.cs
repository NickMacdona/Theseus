using Theseus.Model.Domain;

namespace Theseus.Model.Projects;

/// <summary>
/// The mark of an objective or a phase in the objectives view: the state project.md writes in its heading, whether
/// anything under it waits for the owner, who is working on it, and the plain-word warnings where the file and the facts
/// disagree. The state is never worked out; only the file says it.
/// </summary>
/// <param name="State">The state its heading writes, or null when it writes none.</param>
/// <param name="IsWaitingForYou">Whether an item of Waits for you belongs to it.</param>
/// <param name="Workers">The sessions working on it, or asking the owner something.</param>
/// <param name="Warnings">Where project.md and what Theseus sees disagree, each in a sentence; empty when they agree.</param>
public sealed record Rollup(PlanState? State, bool IsWaitingForYou, IReadOnlyList<string> Workers, IReadOnlyList<string> Warnings)
{
    /// <summary>The state's word, as the heading writes it.</summary>
    public string Word => State?.Word ?? "No state written";

    /// <summary>"Under way", with "◆ Waiting for you" after it when something waits for the owner.</summary>
    public string Text => IsWaitingForYou ? $"{Word} · ◆ Waiting for you" : Word;

    /// <summary>Who is working on it, at most two names: "A, B and 3 more"; empty when nobody is.</summary>
    public string Who => Join(Workers, ", ");

    /// <summary>The bar of its written state alone.</summary>
    public RollupMark StateMark => State switch
    {
        null => RollupMark.NoState,
        { } state when state == PlanState.Done => RollupMark.Done,
        { } state when state == PlanState.UnderWay => RollupMark.UnderWay,
        { } state when state == PlanState.Next => RollupMark.Next,
        _ => RollupMark.Later,
    };

    /// <summary>Its bar: waiting for the user when something does, otherwise its written state.</summary>
    public RollupMark Mark => IsWaitingForYou ? RollupMark.WaitingForYou : StateMark;

    /// <summary>Whether the file and the facts disagree.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>What the mark means, who acts, and what to do.</summary>
    public string ToolTip =>
        (State is null ? "project.md writes no state in its heading. " : $"{State.Word}, as project.md says. ")
        + (IsWaitingForYou ? "Something under it waits for you: see the items under it. " : string.Empty)
        + (Workers.Count == 0 ? "Nobody is working on it." : $"{Join(Workers, " and ")} {(Workers.Count == 1 ? "is" : "are")} working on it.");

    /// <summary>
    /// The mark of one objective from its heading, the pieces serving it and Waits for you: waiting for you holds exactly
    /// when an item of Waits for you belongs to it (<see cref="ObjectiveWaits"/>).
    /// </summary>
    public static Rollup Of(ProjectObjective objective, IReadOnlyList<PieceOfWork> serving, IReadOnlyList<WaitItem> waits)
    {
        ArgumentNullException.ThrowIfNull(objective);
        ArgumentNullException.ThrowIfNull(serving);
        ArgumentNullException.ThrowIfNull(waits);

        IReadOnlyList<string> working = Names(serving.Where(piece => piece.IsCurrentPiece && piece.Card is { IsWorking: true }));
        IReadOnlyList<string> asking = Names(serving.Where(piece => piece.IsCurrentPiece && piece.Card is { Lifecycle: SessionLifecycle.NeedsAttention }));
        bool waiting = ObjectiveWaits.For(objective.Number, serving, waits).Count > 0;

        return new Rollup(objective.State, waiting, waiting ? [.. asking.Union(working)] : working,
            new PlanWarnings().Of(objective, [.. working.Union(asking, StringComparer.OrdinalIgnoreCase)]));
    }

    /// <summary>A phase's mark from its heading and its objectives' marks, in the same order as its objectives.</summary>
    public static Rollup Of(ProjectPhase phase, IReadOnlyList<Rollup> objectives)
    {
        ArgumentNullException.ThrowIfNull(phase);
        ArgumentNullException.ThrowIfNull(objectives);

        return new Rollup(phase.State, objectives.Any(rollup => rollup.IsWaitingForYou),
            [.. objectives.SelectMany(rollup => rollup.Workers).Distinct(StringComparer.Ordinal)], new PlanWarnings().Of(phase));
    }

    private static IReadOnlyList<string> Names(IEnumerable<PieceOfWork> pieces) =>
        [.. pieces.Select(piece => piece.Workstream).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string Join(IReadOnlyList<string> names, string pair) => names.Count <= 2
        ? string.Join(pair, names)
        : $"{names[0]}, {names[1]} and {names.Count - 2} more";
}
