namespace Theseus.Core.Projects;

/// <summary>
/// One line of "Waits for you": what to do, where, and what it unblocks, in plain words, with the button that does it
/// (1.1f G36, G37a). Nothing that waits on the owner appears only inside a box or only in the file.
/// </summary>
/// <param name="Kind">What he does, which picks the button.</param>
/// <param name="Text">The line, in plain words.</param>
/// <param name="Pieces">The pieces it concerns, by name; several for a round's independent checks.</param>
public sealed record WaitItem(WaitKind Kind, string Text, IReadOnlyList<string> Pieces)
{
    /// <summary>The card it concerns, for a report, a question, a block or a proposal; null otherwise.</summary>
    public string? CardKey { get; init; }

    /// <summary>The objective it concerns, for a criterion waiting on the owner; null otherwise.</summary>
    public string? Objective { get; init; }

    /// <summary>
    /// Every objective it concerns: an ask several criteria share is one line for all their objectives
    /// (project-view-scale, 2026-11-24). Empty unless <see cref="Objective"/> is set; its first is that one.
    /// </summary>
    public IReadOnlyList<string> Objectives { get; init; } = [];

    /// <summary>Whom it waits on, for a criterion's ask on someone other than the owner; null for the owner's.</summary>
    public string? Who { get; init; }

    /// <summary>What a criterion's ask asks, without its whom; empty for the other kinds.</summary>
    public string Ask { get; init; } = string.Empty;

    /// <summary>The criteria a criterion's ask covers, which Answer, Mark done and Reassign edit; empty for the other kinds.</summary>
    public IReadOnlyList<WaitCriterion> Criteria { get; init; } = [];

    /// <summary>The proposal it concerns, for a proposal; null otherwise.</summary>
    public string? ProposalId { get; init; }

    /// <summary>The start request it concerns, for a start request; null otherwise.</summary>
    public string? StartRequestId { get; init; }

    /// <summary>
    /// For a tripped breaker, whether its button starts the card again once reset: so for a card Theseus made, a scenario
    /// writer or a verifier, which nothing else would start (Nigel, 2026-11-26). The owner starts his own cards himself.
    /// </summary>
    public bool AndStart { get; init; }

    /// <summary>The work it concerns, by its title, for the question it is asked as (1.6b); null when it concerns none.</summary>
    public string? Subject { get; init; }

    /// <summary>
    /// The question itself, for a session's question or a criterion's ask: its own words, without whom or options (1.6b).
    /// Null for the other kinds, whose question <see cref="Waits.WaitQuestions"/> words.
    /// </summary>
    public string? Question { get; init; }

    /// <summary>For a criterion's ask, what it holds up: "objective 2.4, The factory runs the night without the owner".</summary>
    public string? Holds { get; init; }

    /// <summary>The answers offered with a session's question or a criterion's ask; empty when none were given.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>For a card's wait, whether it waits at a prompt in its terminal, which only its terminal can answer.</summary>
    public bool InTerminal { get; init; }

    /// <summary>When it began waiting, where Theseus knows: a question's asking, a pause's trip.</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>For a criterion's ask of the owner, the phase "Not now" holds it for; null when there is none after the current.</summary>
    public int? NextPhase { get; init; }

    /// <summary>For a criterion's ask held for a later phase, that phase; null for an ask of now (1.6b: listed under Later).</summary>
    public int? LaterPhase { get; init; }

    /// <summary>
    /// Who settles it instead of the owner, such as the session that writes the independent test cases: it is listed as
    /// theirs, never counted as his (1.6b).
    /// </summary>
    public string? RoutedTo { get; init; }

    /// <summary>For a check that cannot run, whether the owner's own stop or pause is what holds it.</summary>
    public Waits.CheckBlock CheckBlock { get; init; }

    /// <summary>Its first answer's label, or null for what is not a wait, such as an answer on its way (1.6b).</summary>
    public string? Button => Waits.WaitQuestions.For(this)?.Answers[0].Label;
}
