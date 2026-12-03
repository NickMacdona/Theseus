using System.Globalization;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Proposals;

namespace Theseus.Model.Projects;

/// <summary>
/// What the top of the project view says (1.1f G33 to G37b, C10): one summary sentence, a line per round, the phase strip,
/// the process tallies, and every thing that waits for the owner. The count in the sentence is the count of the list:
/// one source.
/// </summary>
public sealed class ProjectOverview
{
    private static readonly string[] Numbers = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];

    private ProjectOverview(string sentence, IReadOnlyDictionary<int, string> roundLines, IReadOnlyList<PhaseCell> phases,
        IReadOnlyList<string> tallies, IReadOnlyList<WaitItem> waits, IReadOnlyList<string> underway)
    {
        Sentence = sentence;
        RoundLines = roundLines;
        Phases = phases;
        Tallies = tallies;
        Waits = waits;
        Underway = underway;
    }

    /// <summary>The summary sentence under the project's name (G33).</summary>
    public string Sentence { get; }

    /// <summary>Each round's one line, by its number (C10).</summary>
    public IReadOnlyDictionary<int, string> RoundLines { get; }

    /// <summary>The phase strip, one cell per phase (G34).</summary>
    public IReadOnlyList<PhaseCell> Phases { get; }

    /// <summary>The value of the process, as tallies (G35).</summary>
    public IReadOnlyList<string> Tallies { get; }

    /// <summary>
    /// Everything that asks something of the owner, grouped as G36 groups it (G36, G37a). The sentence, the heading, the
    /// "waiting on you" chip and the project card's badge all count this, so they never disagree (walkthrough rows 6, 14).
    /// </summary>
    public IReadOnlyList<WaitItem> Waits { get; }

    /// <summary>
    /// What Theseus is doing itself for its checks, such as "Checking one build…": said apart from Waits for you, since it
    /// asks nothing.
    /// </summary>
    public IReadOnlyList<string> Underway { get; }

    /// <summary>
    /// What waits on the project's lead rather than the owner, such as "Thirty-five objectives have no workstream yet.":
    /// the lead plans an objective's work, so it is said beside Waits for you and not counted in it (project-view-scale,
    /// 2026-11-24).
    /// </summary>
    public IReadOnlyList<string> ForTheLead { get; init; } = [];

    /// <summary>
    /// The criteria's asks of someone other than the owner in the phases under way, as "Waits on the gateway team: …": said
    /// beside Waits for you and never counted in it.
    /// </summary>
    public IReadOnlyList<WaitItem> Others { get; init; } = [];

    /// <summary>
    /// The criteria's asks in phases not yet started, by phase number, the owner's and others': held under their phase,
    /// not in the band, since the band shows what blocks the phase under way.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<WaitItem>> Held { get; init; } = new Dictionary<int, IReadOnlyList<WaitItem>>();

    /// <summary>The owner's names the asks were read against, for lines written before the <c>on</c> form.</summary>
    public IReadOnlyCollection<string> OwnerNames { get; init; } = [];

    /// <summary>The line its last clear-up leaves under the heading, with Undo and Dismiss, or null.</summary>
    public string? ClearUpNotice { get; init; }

    /// <summary>Works out the overview of a project.</summary>
    /// <param name="file">The project file.</param>
    /// <param name="pieces">Its pieces, as <see cref="PiecesOfWork.Build"/> gave them.</param>
    /// <param name="links">The links; reports waiting for confirmation come from them.</param>
    /// <param name="proposals">Every proposal; the pending ones raised by this project's cards wait for him.</param>
    /// <param name="accepted">How many of its specs he has accepted.</param>
    /// <param name="startRequests">Sessions' requests to start cards he paused; the pending ones for this project's cards wait for him.</param>
    /// <param name="titleOf">A card's title from its key, for a card that works no current piece; null shows the key.</param>
    /// <param name="others">The project's cards that work no current piece, such as its verifiers: one waiting on the owner waits here.</param>
    /// <param name="wrongVerifiers">The project's verifier cards that should not be kept; any makes one line to clear them up.</param>
    /// <param name="clearUpNotice">The line its last clear-up leaves while it can be undone, or null: a notice, not a wait.</param>
    /// <param name="underway">What Theseus is doing itself for its checks, said with nothing to press.</param>
    /// <param name="otherWaits">Lines the shell works out that the file and pieces cannot say, such as a check Theseus cannot start and why.</param>
    /// <param name="ownerNames">The owner's names, for criteria lines written before the <c>on &lt;who&gt;:</c> form.</param>
    public static ProjectOverview For(ProjectFile file, IReadOnlyList<PieceOfWork> pieces, IEnumerable<Link> links,
        IEnumerable<WorkstreamProposal> proposals, int accepted, IEnumerable<StartRequest>? startRequests = null,
        Func<string, string>? titleOf = null, IReadOnlyList<WrongVerifier>? wrongVerifiers = null, string? clearUpNotice = null,
        IReadOnlyList<string>? underway = null, IEnumerable<PieceCard>? others = null, IReadOnlyList<WaitItem>? otherWaits = null,
        IReadOnlyCollection<string>? ownerNames = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(proposals);

        IReadOnlyCollection<string> names = ownerNames ?? [];
        List<(WaitItem Item, int? Phase)> asks = CriterionAsks(file, names);
        List<WaitItem> waits = WaitsOf(file, pieces, [.. links], proposals, startRequests ?? [], titleOf, others ?? []);
        waits.AddRange(asks.Where(ask => ask.Phase is null && ask.Item.Who is null).Select(ask => ask.Item));
        waits.AddRange(otherWaits ?? []);

        if (wrongVerifiers is { Count: > 0 } wrong)
        {
            waits.Insert(0, new WaitItem(WaitKind.ClearVerifiers,
                $"{Capital(Count(wrong.Count, "card"))} Theseus made are not needed: a second copy of a build's independent check, a check of another project's work, or a session writing independent test cases into the wrong folder.",
                []));
        }

        waits = Distinct(waits);

        // An answer on its way asks nothing of him, so it is said with what Theseus is doing itself, not among the waits (1.6b).
        List<string> delivering = waits.Where(wait => wait.Kind == WaitKind.Delivering).Select(wait => $"{wait.Text}: your answer is on its way.").ToList();
        waits = [.. waits.Where(wait => wait.Kind != WaitKind.Delivering)];
        string sentence = SentenceOf(file, pieces, waits);
        Dictionary<int, string> roundLines = file.Rounds.ToDictionary(round => round.Number, round => RoundLine(pieces.Where(piece => piece.Round == round.Number).ToList()));

        int unplanned = file.Objectives.Count(objective => !objective.IsDone && objective.Workstreams.Count == 0);

        return new ProjectOverview(sentence, roundLines, [.. file.Phases.Select(phase => Cell(phase, pieces))],
            TalliesOf(file, pieces, accepted), waits, [.. underway ?? [], .. delivering])
        {
            ClearUpNotice = clearUpNotice,
            Others = [.. asks.Where(ask => ask.Phase is null && ask.Item.Who is not null).Select(ask => ask.Item)],
            Held = asks.Where(ask => ask.Phase is not null).GroupBy(ask => ask.Phase!.Value)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<WaitItem>)[.. group.Select(ask => ask.Item)]),
            OwnerNames = names,
            ForTheLead = unplanned == 0 ? [] : [$"{Capital(Count(unplanned, "objective"))} {(unplanned == 1 ? "has" : "have")} no workstream yet."],
        };
    }

    private static List<WaitItem> WaitsOf(ProjectFile file, IReadOnlyList<PieceOfWork> pieces, List<Link> links,
        IEnumerable<WorkstreamProposal> proposals, IEnumerable<StartRequest> startRequests, Func<string, string>? titleOf,
        IEnumerable<PieceCard> others)
    {
        List<WaitItem> waits = new List<WaitItem>();

        foreach (PieceOfWork piece in pieces)
        {
            PieceStatus status = piece.Status;

            if (piece.Reported is not null)
            {
                waits.Add(new WaitItem(WaitKind.ConfirmAcceptance,
                    "You accepted it in its terminal; it is not recorded until you confirm it here.", [piece.Name]) { Subject = piece.Title });

                continue;
            }

            if (!status.WaitsForYou || (status.State == StageNodeState.HoldoutsNotRun && status.ActsOnCard is null))
            {
                continue;
            }

            WaitKind kind = status.Action switch
            {
                PieceAction.Accept => WaitKind.AcceptSpec,
                PieceAction.Answer => WaitKind.Answer,
                PieceAction.AddToObjective => WaitKind.AddToObjective,
                _ => WaitKind.Unblock,
            };

            string text = status.Question is { } question
                ? Questions.QuestionWords.Named(piece.Title, question)
                : $"{piece.Title}: {status.WhoActs}";

            waits.Add(new WaitItem(kind, text, [piece.Name])
            {
                CardKey = status.ActsOnCard ?? piece.CardKey,
                Subject = piece.Title,
                Question = status.Question?.Text,
                Options = status.Question?.Options ?? [],
                InTerminal = kind == WaitKind.Answer && status.Question is null,
                Prompt = status.Prompt is { } stopped ? Questions.QuestionWords.Holding(stopped) : null,
                Since = status.Question?.AskedUtc,
            });
        }

        // A card working no piece, such as a verifier, shows in no box, so its waiting on the owner is said here or nowhere
        // .
        foreach (PieceCard? card in others.Where(card => card.Lifecycle == SessionLifecycle.NeedsAttention
                                                  || card is { Question: { IsOpen: true, IsGuess: false }, Lifecycle: SessionLifecycle.Ended or SessionLifecycle.NotStarted or SessionLifecycle.Ghost }))
        {
            if (waits.Any(wait => string.Equals(wait.CardKey, card.Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            waits.Add(new WaitItem(WaitKind.Answer, $"{Questions.QuestionWords.Named(card.Title, card.Prompt, card.Question)}; answer it {(card.Prompt is null && card.Question is not null ? "here or in its tab" : "in its tab")}.", [])
            {
                CardKey = card.Key,
                Subject = card.Title,
                Question = card.Prompt is null ? card.Question?.Text : null,
                Options = card.Prompt is null ? card.Question?.Options ?? [] : [],
                InTerminal = card.Prompt is not null || card.Question is null,
                Prompt = card.Prompt is { } stopped ? Questions.QuestionWords.Holding(stopped) : null,
                Since = card.Question?.AskedUtc,
            });
        }

        // An answer given on the board shows until it is delivered, so it is not taken for lost (2.4e).
        IEnumerable<PieceCard> answered = pieces.Where(piece => piece.IsCurrentPiece).Select(piece => piece.Card).OfType<PieceCard>().Concat(others)
            .Where(card => card.Question is { IsOpen: false })
            .DistinctBy(card => card.Key, StringComparer.OrdinalIgnoreCase);

        foreach (PieceCard? card in answered)
        {
            waits.Add(new WaitItem(WaitKind.Delivering, Questions.QuestionWords.Named(card.Title, card.Question!), []) { CardKey = card.Key });
        }

        // Theseus starts a verifier itself as it makes one, so one waits for the owner only when it is
        // neither running nor starting nor reported, whatever its subject's state: this line and its subject's Verify stage
        // say so, with Start again.
        foreach (PieceOfWork piece in pieces)
        {
            foreach (PieceCard? verifier in piece.PendingVerifiers.Where(VerifierCards.NeedsAStart))
            {
                waits.Add(new WaitItem(WaitKind.StartVerifier, VerifierCards.NotRunning(verifier), [piece.Name])
                {
                    CardKey = verifier.Key,
                    Subject = piece.Title,
                });
            }
        }

        // No line asks the owner to start a round's independent checks: Theseus starts each itself once a scenario names
        // the build, and only a start that failed waits for him, as a verifier's Start again above.


        HashSet<string> cards = pieces.Select(piece => piece.CardKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (Link? link in links.Where(link => link.IsActive && link.Kind == LinkKind.ReportsBack && link.LatestReport is not null
                                                 && link.SatisfiedUtc is null && !link.ReportIsRejected && cards.Contains(link.From)))
        {
            PieceOfWork? from = pieces.FirstOrDefault(piece => piece.IsCurrentPiece && Same(piece.CardKey, link.From));
            waits.Add(new WaitItem(WaitKind.ConfirmReport,
                $"{from?.Title ?? link.From} reported back: read it and confirm it on the board, which lets its objective's criteria be ticked.",
                from is null ? [] : [from.Name]) { CardKey = link.From, Subject = from?.Title ?? link.From });
        }

        // A verifier is never a piece, so its report is found from the build it checks.
        foreach (PieceOfWork? piece in pieces.Where(piece => piece.CheckReported is not null))
        {
            waits.Add(new WaitItem(WaitKind.ConfirmReport,
                $"{piece.CheckReported!.Title} reported on {piece.Title}: read it and confirm or reject it on the board.", [piece.Name])
            {
                CardKey = piece.CheckReported.Key,
                Subject = $"the independent check of {piece.Title}",
            });
        }

        foreach (WorkstreamProposal? proposal in proposals.Where(proposal => proposal.IsPending && cards.Contains(proposal.RequesterKey)))
        {
            PieceOfWork? by = pieces.FirstOrDefault(piece => piece.IsCurrentPiece && Same(piece.CardKey, proposal.RequesterKey));
            waits.Add(new WaitItem(WaitKind.Proposal,
                $"{by?.Title ?? proposal.RequesterKey} proposes a new piece of work, {proposal.Request.Title}: approve or reject it.", [])
            {
                CardKey = proposal.RequesterKey,
                ProposalId = proposal.Id,
                Subject = proposal.Request.Title,
            });
        }

        string Title(string key) =>
            pieces.FirstOrDefault(piece => piece.IsCurrentPiece && Same(piece.CardKey, key))?.Title ?? titleOf?.Invoke(key) ?? key;

        HashSet<string> current = pieces.Where(piece => piece.IsCurrentPiece).Select(piece => piece.CardKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (StartRequest? request in startRequests.Where(request => request.IsPending && current.Contains(request.CardKey)))
        {
            waits.Add(new WaitItem(WaitKind.StartRequest,
                $"{Title(request.RequesterKey)} wants to start {Title(request.CardKey)}, which you paused"
                + (string.IsNullOrWhiteSpace(request.Reason) ? "." : $": {request.Reason.Trim()}"), [])
            {
                CardKey = request.CardKey,
                StartRequestId = request.Id,
                Subject = Title(request.CardKey),
            });
        }

        return waits;
    }

    // One line per thing asked of one person, however many criteria wait on it: a real project's 68 owner notes were 47
    // asks, one of them on sixteen criteria. An ask in a phase after the one under way is
    // held there; Phase is null for the phases under way and done.
    private static List<(WaitItem Item, int? Phase)> CriterionAsks(ProjectFile file, IReadOnlyCollection<string> names)
    {
        int current = file.CurrentPhase?.Number ?? int.MaxValue;
        int? next = file.Phases.Select(phase => phase.Number).Where(number => number > current).Order().Cast<int?>().FirstOrDefault();
        Dictionary<string, int> phaseOf = file.Phases.SelectMany(phase => phase.Objectives.Select(objective => (objective.Number, phase.Number)))
            .ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
        IEnumerable<((ProjectObjective Objective, string? Who, string Asked, WaitingAsk Parts, WaitCriterion Criterion) Entry, int? Phase)> entries = file.Objectives
            .SelectMany(objective => objective.Criteria
                .Select((criterion, index) => (Criterion: criterion, Index: index))
                .Where(each => each.Criterion.WaitsOnOwner)
                .SelectMany(each => each.Criterion.Waiting!.OwnerAsks.Select(ask =>
                {
                    // An older line's "Who: what" is read without its whom; its parts are read from what is left.
                    WaitingAsk parts = new WaitingAsk(ask.IsOwner, ask.Asked(names));

                    return (
                        Objective: objective,
                        Who: ask.Who(names),
                        Asked: parts.Question.TrimEnd('.', ' '),
                        Parts: parts,
                        Criterion: new WaitCriterion(objective.Number, objective.Title, each.Index, each.Criterion.Text, ask.What)
                        {
                            IsOwnerAsk = ask.IsOwner,
                            On = ask.On,
                            Asked = ask.Asked(names),
                        });
                })))
            .Select(entry => (Entry: entry, Phase: Later(entry.Objective.Number, entry.Parts.FromPhase)));

        return
        [
            .. entries.GroupBy(each => (each.Phase, Who: each.Entry.Who?.ToUpperInvariant(), Asked: each.Entry.Asked.ToUpperInvariant()))
                .Select(group => (Item: AskLine([.. group.Select(each => each.Entry)], group.Key.Phase, group.Key.Phase is null ? next : null), group.Key.Phase)),
        ];

        // Held for its objective's phase when that is after the current, or for the phase it was put off to (1.6b).
        int? Later(string objective, int? putOff)
        {
            int phase = Math.Max(phaseOf.TryGetValue(objective, out int of) ? of : 0, putOff ?? 0);

            return phase > current ? phase : null;
        }
    }

    private static WaitItem AskLine(List<(ProjectObjective Objective, string? Who, string Asked, WaitingAsk Parts, WaitCriterion Criterion)> entries,
        int? laterPhase, int? nextPhase)
    {
        (ProjectObjective _, string? who, string? asked, WaitingAsk? parts, WaitCriterion _) = entries[0];
        List<ProjectObjective> objectives = entries.Select(entry => entry.Objective).DistinctBy(objective => objective.Number).ToList();
        int criteria = entries.Count;
        string where = objectives.Count == 1
            ? $"objective {objectives[0].Number}, {objectives[0].Title}" + (criteria == 1 ? string.Empty : $", {Count(criteria, "criterion", "criteria")}")
            : $"{Count(criteria, "criterion", "criteria")}, in objectives {List(objectives.Select(objective => objective.Number))}";
        string text = who is null ? $"{Capital(asked)} ({where})." : $"Waits on {who}: {asked} ({where}).";

        return new WaitItem(who is null ? WaitKind.Decide : WaitKind.Outside, text, [])
        {
            Who = who,
            Ask = asked,
            Question = parts.Question,
            Options = parts.Options,
            Holds = where,
            LaterPhase = laterPhase,
            NextPhase = nextPhase,
            Criteria = [.. entries.Select(entry => entry.Criterion)],
            Objective = objectives[0].Number,
            Objectives = [.. objectives.Select(objective => objective.Number)],
        };
    }

    // The same ask of the same person is one line: a card serving two objectives is two pieces, and its question was two
    // lines. A card's question is its session's one question,
    // so it merges across the card's pieces; a block or a spec to accept is the piece's own and keeps its line.
    private static List<WaitItem> Distinct(List<WaitItem> waits) =>
    [
        .. waits.GroupBy(wait => wait.Kind is WaitKind.Answer && wait.CardKey is not null
                ? (wait.Kind, Card: wait.CardKey.ToUpperInvariant(), wait.ProposalId, wait.StartRequestId, Text: string.Empty, Pieces: string.Empty)
                : (wait.Kind, Card: wait.CardKey?.ToUpperInvariant(), wait.ProposalId, wait.StartRequestId, wait.Text, Pieces: string.Join("|", wait.Pieces)))
            .Select(group => group.Skip(1).Aggregate(group.First(), (kept, next) => kept with
            {
                Pieces = [.. kept.Pieces.Union(next.Pieces, StringComparer.Ordinal)],
                Objectives = [.. kept.Objectives.Union(next.Objectives, StringComparer.Ordinal)],
            })),
    ];

    // A line names at most four objectives, so an ask on every objective stays one line.
    private static string List(IEnumerable<string> items)
    {
        List<string> all = items.ToList();

        return all.Count switch
        {
            <= 2 => string.Join(" and ", all),
            <= 4 => $"{string.Join(", ", all[..^1])} and {all[^1]}",
            _ => $"{string.Join(", ", all[..3])} and {Count(all.Count - 3, "more", "more")}",
        };
    }

    private static string SentenceOf(ProjectFile file, IReadOnlyList<PieceOfWork> pieces, List<WaitItem> waits)
    {
        IReadOnlyList<ProjectRound> rounds = file.Rounds;
        ProjectRound latest = rounds[^1];
        // A built piece awaiting its check keeps that state while its session works on, so "moving" also counts a working session.
        List<PieceOfWork> moving = pieces.Where(piece => piece.Round == latest.Number
                                           && (piece.Status.State == StageNodeState.Busy || piece.IsCurrentPiece && piece.Card is { IsWorking: true }))
            .ToList();

        if (rounds.Count == 1)
        {
            string named = moving.Count == 0
                ? "Nothing is moving"
                : Moving(moving);
            string waiting = waits.Count switch
            {
                0 => "Nothing waits for you.",
                1 => $"One thing waits for you: {Uncapital(waits[0].Text)}",
                _ => $"{Capital(Count(waits.Count, "thing"))} wait for you.",
            };

            return $"{named}. {waiting}";
        }

        string movingWords = moving.Count == 0
            ? "nothing is moving"
            : moving.All(piece => piece.Kind == PieceKind.Build)
                ? $"{Count(moving.Count, "build")} {(moving.Count == 1 ? "is" : "are")} under way"
                : $"{Count(moving.Count, "piece of work", "pieces of work")} {(moving.Count == 1 ? "is" : "are")} under way";
        string sentence = $"Round {latest.Number} of {rounds.Count}, {latest.Name}: {movingWords} and "
                       + $"{(waits.Count == 0 ? "nothing waits" : $"{Count(waits.Count, "thing")} {(waits.Count == 1 ? "waits" : "wait")}")} for you.";

        foreach (ProjectRound? round in rounds.Take(rounds.Count - 1))
        {
            sentence += " " + EarlierRound(round, pieces.Where(piece => piece.Round == round.Number).ToList());
        }

        return sentence;
    }

    private static string EarlierRound(ProjectRound round, List<PieceOfWork> pieces)
    {
        int checks = pieces.Count(piece => piece.Status.State == StageNodeState.HoldoutsNotRun);
        int open = pieces.Count(piece => !IsFinished(piece.Status.State) && piece.Status.State != StageNodeState.HoldoutsNotRun);

        return (checks, open) switch
        {
            (0, 0) => $"Round {round.Number} is finished.",
            (_, 0) => $"Round {round.Number}'s build is finished except for {Count(checks, "independent check")}.",
            _ => $"Round {round.Number} has {Count(open, "piece of work", "pieces of work")} still open"
                 + (checks > 0 ? $" and {Count(checks, "independent check")} to run." : "."),
        };
    }

    private static string RoundLine(List<PieceOfWork> pieces)
    {
        if (pieces.Count == 0)
        {
            return "No work yet.";
        }

        IEnumerable<string> parts = pieces.GroupBy(piece => piece.Status.State)
            .OrderBy(group => group.Key)
            .Select(group => $"{Number(group.Count())} {StageNodeStates.Word(group.Key).ToLowerInvariant()}");

        return $"{Capital(Count(pieces.Count, "piece of work", "pieces of work"))}: {string.Join("; ", parts)}.";
    }

    private static PhaseCell Cell(ProjectPhase phase, IReadOnlyList<PieceOfWork> pieces)
    {
        if (phase.Objectives.Count == 0)
        {
            return new PhaseCell(phase, "not planned", StageNodeState.ToDo);
        }

        if (!phase.HasOpenObjective)
        {
            return new PhaseCell(phase, "✓ gate passed", StageNodeState.Done);
        }

        HashSet<string> numbers = phase.Objectives.Select(objective => objective.Number).ToHashSet(StringComparer.Ordinal);
        List<PieceOfWork> inPhase = pieces.Where(piece => piece.ObjectiveNumber is { } number && numbers.Contains(number)).ToList();

        return inPhase.Any(piece => !IsFinished(piece.Status.State)) || phase.Objectives.Any(objective => objective.IsDone)
            ? new PhaseCell(phase, $"● under way · {phase.Objectives.Count(objective => objective.IsDone)} of {phase.Objectives.Count} objectives met",
                StageNodeState.Busy)
            : new PhaseCell(phase, "not started", StageNodeState.ToDo);
    }

    private static List<string> TalliesOf(ProjectFile file, IReadOnlyList<PieceOfWork> pieces, int accepted)
    {
        int gates = file.Phases.Count(phase => phase.Objectives.Count > 0 && !phase.HasOpenObjective);
        int checksRun = pieces.Count(piece => piece.Stages.Any(stage => stage is VerifyStageNode { State: StageNodeState.Done }));
        int checksOutstanding = pieces.Count(piece => piece.Stages.Any(stage => stage.State == StageNodeState.HoldoutsNotRun));
        int reviews = pieces.Count(piece => piece.Stages.Any(stage => stage.Stage == PipelineStage.Review && stage.RecordFile is not null));
        int changes = file.Rounds.Count - 1;

        return
        [
            $"{Count(gates, "phase gate", "phase gates")} passed",
            $"{Count(accepted, "spec", "specs")} accepted by you",
            $"{checksRun} of {checksRun + checksOutstanding} independent checks run",
            $"{Count(reviews, "review", "reviews")} written",
            changes == 0
                ? "1 round: the requirements have not changed"
                : $"{file.Rounds.Count} rounds: the requirements changed {(changes == 1 ? "once" : $"{changes} times")}",
        ];
    }

    private static bool IsFinished(StageNodeState state) => StageNodeStates.IsFinished(state);

    private static string Count(int count, string one, string? many = null) =>
        $"{(count < Numbers.Length ? Numbers[count] : count.ToString(CultureInfo.InvariantCulture))} {(count == 1 ? one : many ?? one + "s")}";

    // Titles are quoted after a lead-in, so each keeps its own capitals and none runs into the verb (Nigel's capture,
    // 2026-11-22: "…obvious: build is being built and Every question…").
    private static string Moving(IReadOnlyList<PieceOfWork> moving)
    {
        static string Quoted(IReadOnlyList<PieceOfWork> pieces)
        {
            List<string> titles = pieces.Select(piece => $"“{piece.Title}”").ToList();

            return titles.Count <= 2 ? string.Join(" and ", titles) : $"{string.Join(", ", titles[..^1])} and {titles[^1]}";
        }

        List<PieceOfWork> built = moving.Where(piece => piece.Kind == PieceKind.Build).ToList();
        List<PieceOfWork> other = moving.Where(piece => piece.Kind != PieceKind.Build).ToList();
        List<string> parts = new List<string>();

        if (built.Count > 0)
        {
            parts.Add($"Being built: {Quoted(built)}");
        }

        if (other.Count > 0)
        {
            parts.Add($"{(parts.Count > 0 ? "under" : "Under")} way: {Quoted(other)}");
        }

        return string.Join("; ", parts);
    }

    private static string Number(int count) => count < Numbers.Length ? Numbers[count] : count.ToString(CultureInfo.InvariantCulture);

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    // Only a line that starts with a counted word is lowered after a colon; a title keeps its own capital.
    private static string Uncapital(string text) =>
        Numbers.Any(number => text.StartsWith(Capital(number) + " ", StringComparison.Ordinal)) ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
