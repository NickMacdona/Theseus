using Theseus.Model.Domain;
using Theseus.Model.Questions;

namespace Theseus.Model.Projects;

/// <summary>
/// Where a piece of work is, with the three answers every state gives (1.1f F31): what it means, who acts next and when,
/// and the action. The box shows the state line and the who-acts line; hover and Properties give the meaning too.
/// </summary>
/// <param name="State">The state its box and the project's counts show.</param>
/// <param name="Text">The state line, such as "Waiting for you: accept the spec."</param>
public sealed record PieceStatus(StageNodeState State, string Text)
{
    /// <summary>Who acts next, and when: the box's who-acts line, in the same words as its "Waits for you" item (G37).</summary>
    public string WhoActs { get; init; } = "No action needed.";

    /// <summary>The box's single primary action when folded.</summary>
    public PieceAction Action { get; init; } = PieceAction.None;

    /// <summary>Whether it waits on the owner, and so is a "Waits for you" item.</summary>
    public bool WaitsForYou { get; init; }

    /// <summary>The question its session asks the owner, which its "Waits for you" item quotes (1.6); null when none.</summary>
    public OwnerQuestion? Question { get; init; }

    /// <summary>The prompt its session is stopped at in its terminal; null when none.</summary>
    public PermissionPrompt? Prompt { get; init; }

    /// <summary>The card the owner acts on, when it is not the piece's own: a verifier asking him something (item 6).</summary>
    public string? ActsOnCard { get; init; }

    /// <summary>The state's mark.</summary>
    public string Mark => StageNodeStates.Mark(State);

    /// <summary>The state's word.</summary>
    public string Word => StageNodeStates.Word(State);

    /// <summary>What the state means.</summary>
    public string Meaning => StageNodeStates.Meaning(State);

    /// <summary>
    /// Works out a piece's status, the first that applies of: a session asking, accepted or under a done objective, stuck,
    /// busy on a stage it named, a gate waiting, being checked, busy with nothing said, kept elsewhere, finished, not in the
    /// project, not started, and otherwise the next stage.
    /// </summary>
    public static PieceStatus For(PieceOfWork piece)
    {
        ArgumentNullException.ThrowIfNull(piece);

        IReadOnlyList<StageNode> stages = piece.Stages;
        PieceCard? card = piece.Card;
        bool isWorking = piece.IsCurrentPiece && card is { IsWorking: true };
        // A question asked outright still waits on the owner once its session has stopped: he answers it on the board, and
        // the answer is given when it next runs (2.4e).
        bool isAsking = piece.IsCurrentPiece
                       && (card is { Lifecycle: SessionLifecycle.NeedsAttention }
                           || card is { Question: { IsOpen: true, IsGuess: false }, Lifecycle: SessionLifecycle.Ended or SessionLifecycle.NotStarted or SessionLifecycle.Ghost });

        if (isAsking)
        {
            if (card!.Prompt is { } prompt)
            {
                return new PieceStatus(StageNodeState.WaitingOnYou, $"Waiting for you: {QuestionWords.Named(piece.Workstream, prompt)}")
                {
                    WhoActs = "You; it does nothing until you answer in its tab.",
                    Action = PieceAction.Answer,
                    WaitsForYou = true,
                    Prompt = prompt,
                };
            }

            return card.Question is { } question
                ? new PieceStatus(StageNodeState.WaitingOnYou, $"Waiting for you: {QuestionWords.Named(piece.Workstream, question)}")
                {
                    WhoActs = QuestionWords.WhoActs(question),
                    Action = PieceAction.Answer,
                    WaitsForYou = true,
                    Question = question,
                }
                : new PieceStatus(StageNodeState.WaitingOnYou, $"Waiting for you: {piece.Workstream} has asked you something in its terminal.")
                {
                    WhoActs = "You; it does nothing until you answer.",
                    Action = PieceAction.Answer,
                    WaitsForYou = true,
                };
        }

        bool blocked = piece.IsCurrentPiece && card is { IsBlocked: true };

        // What the user has accepted is done, whatever its old records lack; a session or a check still at it, or a block, is not.
        bool settled = piece.IsObjectiveDone
                       || (piece.IsAccepted && (piece.HasLeftoverChecks
                                                || !stages.Any(stage => stage.State is StageNodeState.Checking or StageNodeState.Stuck)));

        if (settled && !isWorking && !blocked && !piece.CheckCards.Any(check => check.HasSession))
        {
            return Settled(piece, stages);
        }

        if (stages.FirstOrDefault(stage => stage.State == StageNodeState.Stuck) is { } stuck)
        {
            if (piece.Checks.HasGivenUp)
            {
                return new PieceStatus(StageNodeState.Stuck,
                    $"Stuck: review and tests did not converge after {piece.Checks.Passes.Count} passes. {piece.Checks.Summary}.")
                {
                    WhoActs = $"You: it cannot get past {piece.Checks.Sticking}. Resume it to try again, or change its brief.",
                    WaitsForYou = true,
                };
            }

            return new PieceStatus(StageNodeState.Stuck,
                stuck.IsSessionState ? $"Stuck: {stuck.StatusReason}." : $"Stuck at {stuck.Name}: {stuck.StatusReason}.")
            {
                WhoActs = blocked ? "You: it is marked blocked." : $"{piece.Workstream}; nothing for you unless it asks.",
                Action = stuck is VerifyStageNode && stuck.RecordFile is not null ? PieceAction.OpenEvidence
                    : piece.IsCurrentPiece && card is { HasSession: true } ? PieceAction.Focus : PieceAction.None,
                WaitsForYou = blocked,
            };
        }

        // Evidence missing after later records: nothing blocks it, so not Stuck, and never done or "next" either (G15). A spec
        // waiting on the owner, or a build ahead of it, says so first.
        if (!stages.Any(stage => stage.State == StageNodeState.WaitingOnYou)
            && !(isWorking && piece.AwaitsSpecAcceptance && piece.Kind == PieceKind.Build)
            && stages.FirstOrDefault(stage => stage.Reason == PiecesOfWork.NoEvidenceYet) is { } evidence)
        {
            bool hasSession = piece.IsCurrentPiece && card is { HasSession: true };
            bool canStart = piece.IsCurrentPiece && card is { HasSession: false, CanStart: true };

            return new PieceStatus(isWorking ? StageNodeState.Busy : StageNodeState.ToDo,
                $"Evidence missing at {evidence.Name}: {evidence.Reason}; {(hasSession ? "its session can write it" : "nobody is working on it")}.")
            {
                WhoActs = hasSession ? $"{piece.Workstream}; nothing for you unless it asks."
                    : canStart ? $"{piece.Workstream}, once you start it." : "Nobody yet.",
                Action = hasSession ? PieceAction.Focus : canStart ? PieceAction.Start : PieceAction.None,
            };
        }

        if (isWorking && piece.AwaitsSpecAcceptance && piece.Kind == PieceKind.Build)
        {
            return new PieceStatus(StageNodeState.Busy, "Busy building, ahead of your acceptance of its spec (at its own risk).")
            {
                WhoActs = "You: accept its spec; until you do it builds at its own risk.",
                Action = PieceAction.Accept,
                WaitsForYou = true,
            };
        }

        if (stages.FirstOrDefault(stage => stage.State == StageNodeState.Busy) is { } busy)
        {
            return new PieceStatus(StageNodeState.Busy, $"Busy: {busy.Reason ?? $"working on {busy.Name}"}.")
            {
                WhoActs = $"{piece.Workstream}; no action needed.",
                Action = PieceAction.Focus,
            };
        }

        if (stages.FirstOrDefault(stage => stage.State == StageNodeState.WaitingOnYou) is { } waiting)
        {
            return new PieceStatus(StageNodeState.WaitingOnYou, $"Waiting for you: {waiting.StatusReason}.")
            {
                WhoActs = "You; nothing moves until you do.",
                Action = waiting is SpecStageNode { AwaitsAcceptance: true } ? PieceAction.Accept : PieceAction.None,
                WaitsForYou = true,
            };
        }

        if (stages.Any(stage => stage.State == StageNodeState.Checking))
        {
            return Checking(piece, isWorking);
        }

        if (isWorking)
        {
            return new PieceStatus(StageNodeState.Busy, "Busy, but has not said on what.")
            {
                WhoActs = $"{piece.Workstream}; no action needed.",
                Action = PieceAction.Focus,
            };
        }

        if (stages.Count == 1 && stages[0].State == StageNodeState.RecordsElsewhere)
        {
            return new PieceStatus(StageNodeState.RecordsElsewhere, "Reported back; waiting for your confirmation on the board.")
            {
                WhoActs = "No action needed. Its records are kept outside the project.",
            };
        }

        bool finished = stages.All(stage => StageNodeStates.IsFinished(stage.State));

        bool noSpecHere = stages.Any(stage => stage.Reason == PiecesOfWork.NoSpecHere);

        if (finished && noSpecHere)
        {
            return new PieceStatus(StageNodeState.RecordsElsewhere,
                "Its stages are recorded, but its spec gate is not passed here: no spec.md in its records.")
            {
                WhoActs = "You, if its spec was accepted elsewhere; Theseus has no record of that acceptance.",
                Action = piece.RecordsFolder is null ? PieceAction.None : PieceAction.OpenRecords,
            };
        }

        if (finished)
        {
            return new PieceStatus(StageNodeState.Done, Finished(piece))
            {
                Action = piece.RecordsFolder is null ? PieceAction.None : PieceAction.OpenRecords,
            };
        }

        if (stages.All(stage => stage.State == StageNodeState.HandedOn || StageNodeStates.IsFinished(stage.State) || stage.Stage == PipelineStage.Compound)
            && stages.Any(stage => stage.State == StageNodeState.HandedOn))
        {
            return new PieceStatus(StageNodeState.HandedOn, $"Handed on to {Count(piece.HandedOnTo.Count)}; then its lessons.")
            {
                WhoActs = "The pieces it handed on to; shown under it.",
            };
        }

        bool startable = piece.IsCurrentPiece && card is { HasSession: false, CanStart: true };

        if (!piece.IsListed)
        {
            return new PieceStatus(StageNodeState.NotInProject, "Not started; it is not listed in project.md.")
            {
                WhoActs = "Nobody yet. Add it to an objective, or start it.",
                Action = PieceAction.AddToObjective,
                WaitsForYou = true,
            };
        }

        if (stages.All(stage => stage.State == StageNodeState.ToDo))
        {
            string line = piece.IsFreeform && piece.RecordsFolder is not null && piece.ObjectiveNumber is { } objective
                ? $"Freeform: done when objective {objective} is done."
                : "Not started: no records yet.";

            return new PieceStatus(StageNodeState.ToDo, line)
            {
                WhoActs = startable ? $"{piece.Workstream}, once you start it." : "Nobody yet.",
                Action = startable ? PieceAction.Start : PieceAction.None,
            };
        }

        int next = StageOrder.NextToDo(stages, stage => stage.State);
        string nextName = next < 0 ? stages.First(stage => !StageNodeStates.IsFinished(stage.State)).Name : stages[next].Name;

        return new PieceStatus(StageNodeState.ToDo, $"Next: {nextName}.{(noSpecHere ? " Its spec gate is not passed here: no spec.md in its records." : string.Empty)}")
        {
            WhoActs = startable ? $"{piece.Workstream}, once you start it." : $"{piece.Workstream}, when it gets there.",
            Action = startable ? PieceAction.Start : PieceAction.None,
        };
    }

    private static PieceStatus Settled(PieceOfWork piece, IReadOnlyList<StageNode> stages)
    {
        List<string> missing = [.. stages.Where(stage => !StageNodeStates.IsFinished(stage.State)).Select(stage => stage.Name.ToLowerInvariant())];
        string text = missing.Count == 0 ? Finished(piece)
            : piece.IsBeforeKit && piece.IsObjectiveDone
                ? $"{(piece.Pipeline == PipelineKind.Bug ? "Fixed and checked" : "Done")} before method-v0.2; no {Join(missing)} {(missing.Count == 1 ? "was" : "were")} written."
            : piece.IsObjectiveDone ? $"Done: objective {piece.ObjectiveNumber} is done."
            : "Done: you accepted its report.";

        return new PieceStatus(StageNodeState.Done, text)
        {
            Action = piece.RecordsFolder is null ? PieceAction.None : PieceAction.OpenRecords,
        };
    }

    // A check card asking the owner, or a pass that cannot run, is what its checks wait on him for.
    private static PieceStatus Checking(PieceOfWork piece, bool isWorking)
    {
        if (piece.ChecksHeldBecause is { } held)
        {
            return new PieceStatus(StageNodeState.Checking, $"Review and tests of pass {piece.Checks.Current!.Pass} wait: {held}")
            {
                WhoActs = "You, when you lift the hold; or clear the pass.",
            };
        }

        if (piece.ChecksStalledBecause is { } stalled)
        {
            return new PieceStatus(StageNodeState.Stuck,
                $"Review and tests could not start: pass {piece.Checks.Current!.Pass} is not running, since {stalled}.")
            {
                WhoActs = "You: start review and tests again, or clear the pass.",
                WaitsForYou = true,
            };
        }

        if (piece.CheckCards.FirstOrDefault(card => card.HasSession && (card.Lifecycle == SessionLifecycle.NeedsAttention || card.IsBlocked)) is { } asking)
        {
            return new PieceStatus(StageNodeState.Checking, "Being checked; its check waits for you: "
                + (asking.IsBlocked ? $"{asking.Title} is blocked." : $"{QuestionWords.Named(asking.Title, asking.Prompt, asking.Question)}."))
            {
                WhoActs = "You; the check does nothing until you answer.",
                Action = PieceAction.Answer,
                WaitsForYou = true,
                ActsOnCard = asking.Key,
            };
        }

        string summary = piece.Checks.HasAny ? piece.Checks.Summary : "review and tests start once its builder says it is ready";

        return new PieceStatus(StageNodeState.Checking, $"Being checked: {summary}.")
        {
            WhoActs = piece.Checks.IsUnderway ? "Its Review and Tests cards are checking it; no action needed."
                : !piece.Checks.HasAny ? "Review and tests start once it is ready; no action needed."
                : isWorking ? $"{piece.Workstream} is fixing what was found; Theseus starts the next pass when it is ready."
                : "Theseus starts the next pass itself; no action needed.",
        };
    }

    private static string Finished(PieceOfWork piece)
    {
        if (piece.HandedOnTo.Count > 0)
        {
            return $"Done: handed on to {Count(piece.HandedOnTo.Count)}.";
        }

        return piece.IsBeforeKit ? "Done, before method-v0.2." : "Done.";
    }

    private static string Count(int count) => count == 1 ? "1 piece of work" : $"{count} pieces of work";

    private static string Join(IReadOnlyList<string> words) => words.Count switch
    {
        0 => string.Empty,
        1 => words[0],
        _ => string.Join(", ", words.Take(words.Count - 1)) + " or " + words[^1],
    };
}
