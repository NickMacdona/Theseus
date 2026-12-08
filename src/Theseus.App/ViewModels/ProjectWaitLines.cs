using System.Windows.Input;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Model.Waits;

namespace Theseus.App.ViewModels;

/// <summary>A project view's "Waits for you" items, each as its question with the answers the view can carry out.</summary>
public sealed class ProjectWaitLines
{
    private readonly ProjectViewModel _view;
    private readonly IProjectCommands _actions;
    private readonly ProjectViewEdits? _edits;
    private readonly Func<string?> _leadKey;

    /// <summary>Answers waits for one project view.</summary>
    /// <param name="view">The view whose boxes and links the answers lead to.</param>
    /// <param name="actions">What the view's buttons run.</param>
    /// <param name="edits">Edits of the project file, or null where the view cannot edit.</param>
    /// <param name="leadKey">The project's lead card, or null with none.</param>
    public ProjectWaitLines(ProjectViewModel view, IProjectCommands actions, ProjectViewEdits? edits, Func<string?> leadKey)
    {
        _view = view;
        _actions = actions;
        _edits = edits;
        _leadKey = leadKey;
    }

    // Each kind of wait runs what its piece's own button runs, so the two never disagree (G37).
    // A check that cannot run offers its way on as its button, or none when there is nothing the owner can press.
    // A wait as its question, with the answers this view can carry out. One the owner must answer and cannot is never shown,
    // and is logged as a bug (1.6b); one on others may have none, since it is said as theirs.
    public WaitItemViewModel? Line(WaitItem item, string project, bool answerable = true)
    {
        if (WaitQuestions.For(item) is not { } question)
        {
            return null;
        }

        if (item.Kind is WaitKind.Decide && item.Options.Count == 0)
        {
            WaitsLog.Once($"An ask of the owner has no options, so only an answer in his own words is offered: {question.Question}");
        }

        List<WaitAnswerViewModel> answers =
        [
            .. question.Answers.Select(answer => AnswerCommand(item, question, answer, project) switch
            {
                UnavailableCommand off => new WaitAnswerViewModel(answer.Label, off.Reason, off, answer.Action == WaitAnswerAction.OwnWords),
                { } command => new WaitAnswerViewModel(answer.Label, answer.Then, command, answer.Action == WaitAnswerAction.OwnWords),
                null => null,
            }).OfType<WaitAnswerViewModel>(),
        ];

        // Its own answers cannot be carried out here, such as a plan not yet readable: it still counts on the board and in the
        // sentence, so it shows, with the way to the work whose own buttons settle it (review of 1.6b, finding 5).
        if (answers.Count == 0 && answerable && item.Pieces.Count > 0 && _view.AllNodes.FirstOrDefault(each => each.Name == item.Pieces[0]) is { } work)
        {
            WaitsLog.Once($"A wait's own answers cannot be carried out, so it offers its work instead: {item.Kind}, {question.Question}");
            answers.Add(new WaitAnswerViewModel("Show its work", "The project view moves to the work, where its own buttons are.",
                new Command(_ => _view.Select(work))));
        }

        if (answers.Count == 0 && answerable)
        {
            WaitsLog.Once($"A wait has no answer this view can carry out, so it is not shown: {item.Kind}, {question.Question}");

            return null;
        }

        if (CodesFor(item) is not { } codes)
        {
            return new WaitItemViewModel(item, question, answers);
        }

        return new WaitItemViewModel(item, question, answers, codes, token => _view.QuestionLinkTarget(codes, token));
    }

    // A question to the owner, asked with ask_owner or parked with set_waiting, is asked in this project, since the overview
    // lists this project's waits only; its codes name this project's cards by their whole titles. A piece's
    // own question names the card working it, not the piece.
    private QuestionCardCodes? CodesFor(WaitItem item)
    {
        if (item is not { Kind: WaitKind.Answer or WaitKind.Decide, Question: not null })
        {
            return null;
        }

        List<NamedCard> cards = [.. _view.AllNodes.Select(node => new NamedCard(node.Piece.CardKey, node.Piece.Card?.Title ?? node.Workstream))];
        string? asking = item.CardKey is { } key
            ? cards.FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase))?.Title ?? item.Subject ?? key
            : null;

        return new QuestionCardCodes(new QuestionAsker(item.CardKey, asking, _view.Name, _view.Title), cards);
    }

    private System.Windows.Input.ICommand? AnswerCommand(WaitItem item, WaitQuestion question, WaitAnswer answer, string project)
    {
        PieceNodeViewModel? node = item.Pieces.Count == 0 ? null : _view.AllNodes.FirstOrDefault(each => each.Name == item.Pieces[0]);
        string? card = item.CardKey;

        return (answer.Action, item.Kind) switch
        {
            (WaitAnswerAction.Choose, WaitKind.Decide) when CanEdit => new Command(_ => Record(item, question.Question, answer.Value!)),
            (WaitAnswerAction.OwnWords, WaitKind.Decide) when CanEdit => new Command(_ =>
            {
                if (_edits!.AskText!("Your answer", question.Question, string.Empty) is { Length: > 0 } words)
                {
                    Record(item, question.Question, words.Trim());
                }
            }),
            (WaitAnswerAction.NotNow, WaitKind.Decide) when CanEdit && int.TryParse(answer.Value, out int phase) => new Command(_ =>
                _edits!.EditFile!(text => ProjectFileEditor.AddDecision(WaitEdits.Later(text, item.Criteria, phase), Today(),
                    $"Not now, asked again when phase {phase} starts: {question.Question}", "owner"), $"Moved to Later in {_view.Title}.")),
            (WaitAnswerAction.Choose, WaitKind.Answer) when card is not null =>
                Run(ProjectCommand.AnswerQuestion, () => _actions.AnswerQuestion(card, answer.Value)),
            (WaitAnswerAction.OwnWords, WaitKind.Answer) when card is not null => Run(ProjectCommand.AnswerQuestion, () => _actions.AnswerQuestion(card, null)),
            (WaitAnswerAction.GoToTerminal, WaitKind.Unblock) when node?.PrimaryAction is { } action => action.Command,
            (WaitAnswerAction.GoToTerminal, _) when card is not null => new Command(_ => _actions.Focus(card)),
            (WaitAnswerAction.ReadAndDecide, WaitKind.AcceptSpec or WaitKind.ConfirmAcceptance) when node?.Spec is { } spec =>
                new Command(_ => _actions.OpenSpec(spec)),
            (WaitAnswerAction.ReadAndDecide, WaitKind.AcceptSpec) when node?.PrimaryAction is { } action => action.Command,
            (WaitAnswerAction.RecordAcceptance, _) when node?.Spec is { } spec => new Command(_ => _actions.AcceptSpec(spec)),
            (WaitAnswerAction.ReadAndDecide, WaitKind.Proposal) when item.ProposalId is { } proposal && _actions.WhyNot(ProjectCommand.ReviewProposal) is null =>
                new Command(_ => _actions.ReviewProposal(proposal)),
            (WaitAnswerAction.ReadAndDecide, WaitKind.ConfirmReport) when item.ReportLink is { LatestReport: { } report } link =>
                Run(ProjectCommand.OpenReport, () => _actions.OpenReport(link.Id, report.AtUtc, report.Document)),
            (WaitAnswerAction.ReadAndDecide, WaitKind.ConfirmReport or WaitKind.Proposal) when card is not null =>
                Run(ProjectCommand.OpenLinks, () => _actions.OpenLinks(card)),
            (WaitAnswerAction.LetItRun, WaitKind.ChecksStuck) when card is not null && _actions.WhyNot(ProjectCommand.UnpauseAndStart) is null =>
                new Command(_ => _actions.UnpauseAndStart(card)),
            (WaitAnswerAction.StartChecksAgain, _) when card is not null => _actions.ChecksHold(card) is { } hold
                ? new UnavailableCommand(hold)
                : Run(ProjectCommand.StartChecksAgain, () => _actions.StartChecksAgain(card)),
            (WaitAnswerAction.ClearChecks, _) when card is not null => Run(ProjectCommand.ClearChecks, () => _actions.ClearChecks(card)),
            (WaitAnswerAction.LetItRun, _) when item.AndStart && card is not null =>
                Run(ProjectCommand.ResetBreakerAndStart, () => _actions.ResetBreakerAndStart(card)),
            (WaitAnswerAction.LetItRun, _) when !item.AndStart && card is not null => Run(ProjectCommand.ResetBreaker, () => _actions.ResetBreaker(card)),
            (WaitAnswerAction.LeavePaused, _) when card is not null && item.Since is { } since =>
                Run(ProjectCommand.LeavePaused, () => _actions.LeavePaused(card, since)),
            (WaitAnswerAction.AllowStart, _) when item.StartRequestId is { } request =>
                Run(ProjectCommand.AnswerStartRequest, () => _actions.AnswerStartRequest(request, true)),
            (WaitAnswerAction.KeepPaused, _) when item.StartRequestId is { } request =>
                Run(ProjectCommand.AnswerStartRequest, () => _actions.AnswerStartRequest(request, false)),
            (WaitAnswerAction.ChooseObjective, _) when card is not null => Run(ProjectCommand.AddToProject, () => _actions.AddToProject(project, card)),
            (WaitAnswerAction.ChangeLimit, _) => Run(ProjectCommand.OpenOptions, _actions.OpenOptions),
            (WaitAnswerAction.ClearUp, _) => Run(ProjectCommand.ClearVerifiers, () => _actions.ClearVerifiers(project)),
            (WaitAnswerAction.OpenCard, _) when card is not null => Run(ProjectCommand.OpenCard, () => _actions.OpenCard(card)),
            (WaitAnswerAction.KeepInProject, _) when card is not null && answer.Value is { } keep =>
                Run(ProjectCommand.KeepInProject, () => _actions.KeepInProject(card, keep)),
            (WaitAnswerAction.AskLead, _) when _leadKey() is { } lead => Run(ProjectCommand.TellCard, () =>
            {
                _actions.TellCard(lead, $"The owner asks you to chase this in {_view.Title}: {question.Question} Record the answer with record_decision, "
                                        + "and take the ask off its criterion with set_waiting.");
                _actions.Focus(lead);
            }),
            _ => null,
        };
    }

    // A command this host cannot run still shows, disabled, saying why.
    private ICommand Run(ProjectCommand command, Action run) =>
        _actions.WhyNot(command) is { } reason ? new UnavailableCommand(reason) : new Command(_ => run());

    private bool CanEdit => _edits?.EditFile is not null && _edits.AskText is not null;

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    // An answer to a criterion's ask clears it from every criterion it covers, and is recorded so it is not asked again.
    private void Record(WaitItem item, string question, string answer) =>
        _edits!.EditFile!(text => ProjectFileEditor.AddDecision(WaitEdits.Clear(text, item.Criteria), Today(),
            $"{WaitEdits.AnsweredPrefix}{question} → {answer}", "owner"), $"Recorded your answer in {_view.Title}.");
}
