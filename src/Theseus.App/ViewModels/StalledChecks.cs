using Theseus.App.Services;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// What the owner does with a coding step whose pass of review and tests is stalled: starts it again, or clears it, from
/// its Waits line or its box, where Independent check… is offered too while no check card runs.
/// </summary>
public sealed class StalledChecks
{
    private readonly Action<string> _ask;
    private readonly Func<string, string?> _holdOf;
    private readonly Func<string, CheckStepFacts?> _stepOf;
    private readonly StepCheckRecordBook _records;
    private readonly Func<string, WorkstreamCardViewModel?> _cardOf;
    private readonly ICheckLog _log;
    private readonly Action _refresh;

    /// <summary>Creates the owner's way out of a stalled pass.</summary>
    /// <param name="ask">Asks for a building card's pass again, as its step's own ask does.</param>
    /// <param name="holdOf">What holds a building card's checks now, in words naming the card or its project, or null.</param>
    /// <param name="stepOf">A building card's coding step, by key, or null.</param>
    /// <param name="records">Every step's check records.</param>
    /// <param name="cardOf">A card on the board, by key, or null.</param>
    /// <param name="log">Where what the owner chose is said.</param>
    /// <param name="refresh">Reads the board again.</param>
    public StalledChecks(Action<string> ask, Func<string, string?> holdOf, Func<string, CheckStepFacts?> stepOf, StepCheckRecordBook records,
        Func<string, WorkstreamCardViewModel?> cardOf, ICheckLog log, Action refresh)
    {
        _ask = ask;
        _holdOf = holdOf;
        _stepOf = stepOf;
        _records = records;
        _cardOf = cardOf;
        _log = log;
        _refresh = refresh;
    }

    /// <summary>What holds a building card's checks now, or null: shown in place of what Start again does.</summary>
    public string? HoldOf(string builder) => _holdOf(builder);

    /// <summary>
    /// Start again: the pass keeps its number, its cards are planned afresh and each half not yet in is started. While its
    /// card or project is held, nothing starts: the hold is logged and the board read again, so its Waits line and box say it.
    /// </summary>
    public void StartAgain(string builder)
    {
        if (_holdOf(builder) is { } hold)
        {
            _log.Did(builder, $"the owner's Start again did not start it: {hold}");
            _refresh();

            return;
        }

        _log.Did(builder, "the owner starts its stalled pass again");
        _ask(builder);
    }

    /// <summary>Clear the pass: dropped, with any half it has, so none is under way.</summary>
    public void Clear(string builder)
    {
        if (_stepOf(builder) is not { } step)
        {
            return;
        }

        _records.Of(step.RecordsFolder).Clear();
        _log.Did(builder, "the owner cleared its stalled pass");
        _refresh();
    }

    /// <summary>The buttons a stalled or held step's box offers; none while its pass runs, is a leftover, or it has none.</summary>
    public IReadOnlyList<PieceActionViewModel> ActionsFor(PieceOfWork piece)
    {
        ArgumentNullException.ThrowIfNull(piece);

        if ((piece.ChecksStalledBecause ?? piece.ChecksHeldBecause) is null || _cardOf(piece.CardKey) is not { } card)
        {
            return [];
        }

        bool canVerify = card.VerifyWithHoldoutsCommand?.CanExecute(null) == true;
        string? hold = _holdOf(card.Key);

        return
        [
            new PieceActionViewModel("Start review and tests again", () => StartAgain(card.Key), hold is null,
                hold ?? $"Plan {card.Title}'s Review and Tests cards afresh in its worktree and start them") { Note = hold },
            new PieceActionViewModel("Clear the pass", () => Clear(card.Key), toolTip: $"Drop {card.Title}'s stalled pass, so none is under way"),
            new PieceActionViewModel("Independent check…", () => card.VerifyWithHoldoutsCommand?.Execute(null), canVerify,
                canVerify ? card.VerifyToolTip : card.VerifyOffReason ?? card.VerifyToolTip),
        ];
    }
}
