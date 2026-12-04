using System.Globalization;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// Draws a project view from what was read, keeping what is on screen: a box, heading or round already shown for the
/// same piece, objective, phase or round takes the new reading in place, so its fold, selection and focus stay. New
/// ones are added and gone ones dropped.
/// </summary>
internal sealed class ProjectViewBuilder
{
    private static readonly StageAction[] BoxActionOrder =
    [
        StageAction.OpenSpec, StageAction.AcceptSpec, StageAction.VerifyWithHoldouts, StageAction.CheckNow, StageAction.Focus, StageAction.Start,
        StageAction.Stop, StageAction.OpenRecords,
    ];

    private readonly ProjectViewModel _view;
    private readonly ProjectViewPosition _position;
    private readonly IProjectCommands _actions;
    private readonly ProjectViewEdits? _edits;
    private readonly PieceActions _pieceActions;
    private readonly ProjectWaitLines _waitLines;
    private readonly KeptList _kept = new KeptList();
    private bool _changed;

    public ProjectViewBuilder(ProjectViewModel view, ProjectViewPosition position, IProjectCommands actions, ProjectViewEdits? edits)
    {
        _view = view;
        _position = position;
        _actions = actions;
        _edits = edits;
        _pieceActions = new PieceActions(actions);
        _waitLines = new ProjectWaitLines(view, actions, edits, () => view.LeadKey);
    }

    /// <summary>Draws the view from a reading; true when anything it shows changed.</summary>
    public bool Fill(ProjectViewSource source)
    {
        ProjectFile file = source.File;
        PieceTree tree = PieceTree.Build(source.Pieces, source.Links, file.Rounds);
        _changed = _view.Overview is null || _view.Overview.Sentence != source.Overview.Sentence;
        _view.Overview = source.Overview;
        _view.Title = file.Title;
        _view.Summary = ProjectSummary.For(source.Pieces);
        FillLead(file, source);

        Dictionary<string, SpecAtGate> specs = new ProjectRecordsAtHand(source.Reading).Specs(file.Name, source.Pieces);
        FillBoxes(source, tree, specs);
        _view.Tabs = SameTabs(_view.Tabs, source.Tabs) ? _view.Tabs : source.Tabs;
        _view.WaitingSpecs = [.. source.Pieces.Select(piece => specs.GetValueOrDefault(piece.Name)).OfType<SpecAtGate>()];

        Dictionary<PieceOfWork, PieceNodeViewModel> byPiece = _view.AllNodes.ToDictionary(node => node.Piece);
        _view.Rounds = Kept(_view.Rounds, [.. tree.Rounds.Select((round, index) => RoundFor(round, tree.Rounds.ElementAtOrDefault(index + 1)?.Round,
            index == tree.Rounds.Count - 1, file, byPiece))], round => round.Round.Number, (old, fresh) => old.Refresh(fresh));

        _view.Waits = Lines(_view.Waits, [.. source.Overview.Waits.Select(item => _waitLines.Line(item, source.Reading.Name)).OfType<WaitItemViewModel>()]);
        _view.OtherWaits = Lines(_view.OtherWaits,
            [.. source.Overview.Others.Select(item => _waitLines.Line(item, source.Reading.Name, answerable: false)).OfType<WaitItemViewModel>()]);
        FillCounts();
        _view.Phases = Kept(_view.Phases, [.. ObjectiveGrouping.Phases(file, source.Pieces).Select(group => PhaseFor(group, byPiece))],
            phase => phase.Number, (old, fresh) => old.Refresh(fresh));
        _view.Unlisted = Kept(_view.Unlisted, ObjectiveGrouping.Unlisted(source.Pieces) is { } unlisted ? [ObjectiveFor(unlisted, null, byPiece)] : [],
            objective => objective.Number, (old, fresh) => old.Refresh(fresh));

        return _changed;
    }

    private void FillLead(ProjectFile file, ProjectViewSource source)
    {
        if ((source.Lead ?? ProjectLead.KeyOf(file, new Dictionary<string, string>())) is not { } leadKey)
        {
            _view.LeadName = null;
            _view.LeadKey = null;
            _view.LeadText = string.Empty;
            _view.FocusLeadCommand = null;
            _view.FocusLeadToolTip = string.Empty;

            return;
        }

        PieceCard? card = source.Pieces.Select(piece => piece.Card).FirstOrDefault(each => string.Equals(each?.Key, leadKey, StringComparison.OrdinalIgnoreCase));
        string state = card switch
        {
            null => "not on the board",
            { IsWorking: true } => "busy",
            { Lifecycle: Theseus.Model.Domain.SessionLifecycle.NeedsAttention } => "asking you something",
            { HasSession: true } => "idle",
            _ => "no session",
        };
        _view.LeadName = card?.Title ?? leadKey;
        _view.LeadKey = leadKey;
        _view.LeadText = $"Lead: {_view.LeadName} · {state}";
        _view.FocusLeadCommand = new Command(_ => _actions.Focus(leadKey), _ => card?.HasSession == true);
        _view.FocusLeadToolTip = card?.HasSession == true
            ? $"Bring {card.Title}'s terminal forward"
            : $"{card?.Title ?? leadKey} has no session: start it first";
    }

    private void FillBoxes(ProjectViewSource source, PieceTree tree, Dictionary<string, SpecAtGate> specs)
    {
        IReadOnlyDictionary<PieceOfWork, IReadOnlyList<string>> marks = ObjectiveGrouping.Marks(tree);
        Dictionary<PieceOfWork, PieceOfWork> parents = tree.All.SelectMany(node => node.Children.Select(child => (Child: child.Piece, Parent: node.Piece)))
            .ToDictionary(pair => pair.Child, pair => pair.Parent);
        Dictionary<string, PieceNodeViewModel> shown = _view.AllNodes.GroupBy(node => node.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        PieceNodeViewModel Node(PieceNode node)
        {
            List<PieceNodeViewModel> children = [.. node.Children.Select(Node)];
            PieceNodeViewModel fresh = NodeFor(node, children, source, tree, parents, specs.GetValueOrDefault(node.Piece.Name),
                marks.GetValueOrDefault(node.Piece) ?? []);

            if (!shown.Remove(node.Piece.Name, out PieceNodeViewModel? kept))
            {
                _changed = true;

                return fresh;
            }

            _changed |= kept.Refresh(fresh, children);

            return kept;
        }

        IReadOnlyList<PieceNodeViewModel> roots = [.. tree.Roots.Select(Node)];
        _changed |= shown.Count > 0;
        _view.Roots = _kept.Of(_view.Roots, roots);
    }

    private PieceNodeViewModel NodeFor(PieceNode node, IReadOnlyList<PieceNodeViewModel> children, ProjectViewSource source, PieceTree tree,
        IReadOnlyDictionary<PieceOfWork, PieceOfWork> parents, SpecAtGate? spec, IReadOnlyList<string> crossMarks)
    {
        PieceOfWork piece = node.Piece;
        List<PieceActionViewModel> starts = _pieceActions.VerifierStarts(piece);
        List<StageNodeViewModel> stages = piece.Stages
            .Select((stage, index) => new StageNodeViewModel(stage, index, _view.Select,
                [.. stage.Actions.Select(offer => _pieceActions.Action(offer, piece, stage, spec)), .. stage.Stage == PipelineStage.Verify ? starts : []]))
            .ToList();
        List<PieceActionViewModel> boxActions = BoxActions(piece, spec, starts);
        PieceActionViewModel? addToProject = piece.IsListed
            ? null
            : new PieceActionViewModel(ProjectViewModel.AddToProjectLabel, () => _actions.AddToProject(source.Reading.Name, piece.CardKey),
                _actions.WhyNot(ProjectCommand.AddToProject) is null,
                _actions.WhyNot(ProjectCommand.AddToProject) ?? $"Add {piece.Workstream} to an objective of this project in project.md");

        if (addToProject is not null)
        {
            boxActions.Add(addToProject);
        }

        boxActions.AddRange(_actions.CardActions(piece));

        return new PieceNodeViewModel(node, children, stages, boxActions, PieceFolds.IsOpen(_position.Folds, piece.Name), _view.Toggle, _view.Select)
        {
            LinkLines = new PieceLinkLines(source.Links, tree, parents).For(node),
            Evidence = new ProjectRecordsAtHand(source.Reading).EvidenceOf(piece.Name),
            Objective = piece.ObjectiveNumber is { } number ? source.File.Objectives.FirstOrDefault(objective => objective.Number == number) : null,
            Spec = spec,
            CrossMarks = crossMarks,
            AddToProject = addToProject,
            Proposals = piece.IsCurrentPiece ? _actions.ProposalsOf(piece.CardKey) : [],
            ServesCommand = piece.ObjectiveNumber is { } served ? new Command(_ => _view.GoToObjective(served)) : null,
            LaterReport = piece.LaterReport is { } later && piece.LaterReportLink is { } link && !_actions.ReportOpened(link, later.AtUtc)
                ? later
                : null,
            OpenLaterReport = piece.LaterReport is { } shown && piece.LaterReportLink is { } on
                ? new Command(_ => _actions.OpenReport(on, shown.AtUtc, shown.Document), _ => System.IO.File.Exists(shown.Document), _view)
                : null,
            // Only where starting it is the box's next step: a built piece waiting for its check keeps its own answer.
            StartedBy = piece.Status.Action == PieceAction.Start && boxActions.Any(action => action.Label == WhoStarts.StartAnywayLabel)
                ? _actions.WhoStarts(piece.CardKey)?.Line
                : null,
        };
    }

    // Each kind of action once, in order; a stage's own record is opened from its menu or Properties. The way on, as a
    // link, follows the button it unblocks.
    private List<PieceActionViewModel> BoxActions(PieceOfWork piece, SpecAtGate? spec, List<PieceActionViewModel> starts)
    {
        List<PieceActionViewModel> actions = piece.Stages
            .SelectMany(stage => stage.Actions.Where(offer => offer.Action != StageAction.OpenRecord).Select(offer => (Offer: offer, Stage: stage)))
            .GroupBy(entry => entry.Offer.Action)
            .OrderBy(group => Array.IndexOf(BoxActionOrder, group.Key))
            .Select(group => _pieceActions.Action(group.First().Offer, piece, group.First().Stage, spec))
            .ToList();

        for (int index = actions.Count - 1; index >= 0; index--)
        {
            StageActionOffer? offer = piece.Stages.SelectMany(stage => stage.Actions).FirstOrDefault(each => each.Label == actions[index].Label);

            if (!actions[index].IsEnabled && offer is not null && _actions.WayOn(piece.CardKey, offer.Action) is { } wayOn)
            {
                actions.Insert(index + 1, wayOn);
            }
        }

        actions.AddRange(starts);

        return actions;
    }

    // Headings start open and a done phase folded; after that, as the owner left them.
    private PhaseHeadingViewModel PhaseFor(PhaseGroup group, IReadOnlyDictionary<PieceOfWork, PieceNodeViewModel> byPiece)
    {
        string title = $"Phase {group.Phase.Number.ToString(CultureInfo.InvariantCulture)}: {group.Phase.Name}";
        IReadOnlyList<ObjectiveHeadingViewModel> shown = _view.Phases.FirstOrDefault(phase => phase.Number == group.Phase.Number)?.Objectives ?? [];
        IReadOnlyList<ObjectiveHeadingViewModel> objectives = Kept(shown, [.. group.Objectives.Select(objective => ObjectiveFor(objective, title, byPiece))],
            objective => objective.Number, (old, fresh) => old.Refresh(fresh));
        IReadOnlyList<WaitItemViewModel> held = [.. _view.Overview.Held.GetValueOrDefault(group.Phase.Number, [])
            .Select(item => _waitLines.Line(item, _view.Name, answerable: item.Who is null)).OfType<WaitItemViewModel>()];

        return new PhaseHeadingViewModel(group, objectives,
            PieceFolds.IsOpen(_position.Folds, PieceFolds.PhaseEntry(group.Phase.Name), !group.IsDone), _view.ToggleFold, _view.Select, _edits)
        {
            Held = held,
            RespondCommand = held.Count == 0 ? null : new Command(_ => _view.Respond(held.Select(line => line.Item))),
        };
    }

    private ObjectiveHeadingViewModel ObjectiveFor(ObjectiveGroup group, string? phaseTitle, IReadOnlyDictionary<PieceOfWork, PieceNodeViewModel> byPiece) =>
        new(group, phaseTitle, [.. group.Pieces.Select(piece => byPiece[piece])],
            PieceFolds.IsOpen(_position.Folds, group.Objective is { } objective ? PieceFolds.ObjectiveEntry(objective.Title) : PieceFolds.UnlistedEntry,
                group.Objective?.IsMarkedDone != true),
            _view.ToggleFold, _view.Select, _edits, _view.Waits, _view.Overview.OwnerNames);

    private RoundViewModel RoundFor(PieceRound round, ProjectRound? next, bool isLatest, ProjectFile file,
        IReadOnlyDictionary<PieceOfWork, PieceNodeViewModel> byPiece)
    {
        int number = round.Round.Number;
        List<PieceNodeViewModel> boxes = round.All.Select(node => byPiece[node.Piece]).ToList();
        IReadOnlyList<RoundWorkGroupViewModel> shown = _view.Rounds.FirstOrDefault(each => each.Round.Number == number)?.Items ?? [];
        IReadOnlyList<RoundWorkGroupViewModel> items = Kept(shown, WorkGroups(number, file, boxes), group => group.FoldName, (old, fresh) => old.Refresh(fresh));
        List<RoundObjectiveViewModel> objectives = file.Objectives.Where(objective => objective.Round == number)
            .Select(objective => new RoundObjectiveViewModel(objective, new Command(_ => _view.GoToObjective(objective.Number))))
            .ToList();

        return new RoundViewModel(round.Round, next, isLatest, objectives, items, boxes, RoundViewModel.IsOpenIn(_position.Folds, number, isLatest),
            _view.ToggleFold)
        {
            Line = _view.Overview.RoundLines.GetValueOrDefault(number) ?? string.Empty,
        };
    }

    // In the plan's order: phase by phase, objective by objective; what no project file lists comes last.
    private List<RoundWorkGroupViewModel> WorkGroups(int round, ProjectFile file, List<PieceNodeViewModel> boxes)
    {
        List<RoundWorkGroupViewModel> groups = [];

        foreach (ProjectPhase phase in file.Phases)
        {
            string phaseTitle = $"Phase {phase.Number.ToString(CultureInfo.InvariantCulture)}: {phase.Name}";
            bool first = true;

            foreach (ProjectObjective objective in phase.Objectives)
            {
                List<PieceNodeViewModel> serving = [.. boxes.Where(box => box.Piece.ObjectiveNumber == objective.Number)];

                if (serving.Count > 0)
                {
                    groups.Add(WorkGroup(round, objective, phaseTitle, first, serving));
                    first = false;
                }
            }
        }

        List<PieceNodeViewModel> unlisted = [.. boxes.Where(box => box.Piece.ObjectiveNumber is null
            || file.Objectives.All(objective => objective.Number != box.Piece.ObjectiveNumber))];

        if (unlisted.Count > 0)
        {
            groups.Add(WorkGroup(round, null, null, false, unlisted));
        }

        return groups;
    }

    private RoundWorkGroupViewModel WorkGroup(int round, ProjectObjective? objective, string? phaseTitle, bool startsPhase,
        List<PieceNodeViewModel> boxes) =>
        new(round, objective, phaseTitle, startsPhase, boxes,
            PieceFolds.IsOpen(_position.Folds, RoundWorkGroupViewModel.Entry(round, objective?.Number), objective?.IsMarkedDone != true),
            _view.ToggleFold);

    private void FillCounts()
    {
        IReadOnlyList<StateCountViewModel> counts = [.. StateCountViewModel.For(_view.Summary, zeros: true, _view.Waits.Count).Select(chip => chip with
        {
            Command = new Command(_ => _view.ToggleFilter(chip.State,
                System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))),
        })];

        if (!_view.Counts.Select(chip => (chip.State, chip.Text)).SequenceEqual(counts.Select(chip => (chip.State, chip.Text))))
        {
            _view.Counts = counts;
        }
    }

    // The heading already shown for the same key takes the new one's content; the list is kept while its items are.
    private IReadOnlyList<T> Kept<T, TKey>(IReadOnlyList<T> shown, IReadOnlyList<T> fresh, Func<T, TKey> key, Action<T, T> refresh) where T : class
    {
        List<T> result = [];

        foreach (T next in fresh)
        {
            if (shown.FirstOrDefault(old => EqualityComparer<TKey>.Default.Equals(key(old), key(next))) is { } old)
            {
                refresh(old, next);
                result.Add(old);
            }
            else
            {
                _changed = true;
                result.Add(next);
            }
        }

        IReadOnlyList<T> kept = _kept.Of(shown, result);
        _changed |= !ReferenceEquals(kept, shown);

        return kept;
    }

    // A line of Waits for you is kept while it asks the same thing with the same answers, so its buttons keep their focus.
    private IReadOnlyList<WaitItemViewModel> Lines(IReadOnlyList<WaitItemViewModel> shown, IReadOnlyList<WaitItemViewModel> fresh)
    {
        IReadOnlyList<WaitItemViewModel> kept = _kept.Of(shown, fresh);
        _changed |= !ReferenceEquals(kept, shown);

        return kept;
    }

    private static bool SameTabs(IReadOnlyList<ProjectTabViewModel> shown, IReadOnlyList<ProjectTabViewModel> fresh) =>
        shown.Select(tab => (tab.Name, tab.Title, tab.IsOpen, tab.ColourHex, tab.WaitingCount))
            .SequenceEqual(fresh.Select(tab => (tab.Name, tab.Title, tab.IsOpen, tab.ColourHex, tab.WaitingCount)));
}
