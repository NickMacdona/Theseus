using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>The buttons of a piece's box and stages, each running what the shell runs for its card.</summary>
public sealed class PieceActions
{
    private readonly ProjectViewActions _actions;

    /// <summary>Makes the buttons of one project view's boxes.</summary>
    public PieceActions(ProjectViewActions actions)
    {
        _actions = actions;
    }

    /// <summary>One offered action as its button: disabled with its reason when it cannot run.</summary>
    public PieceActionViewModel Action(StageActionOffer offer, PieceOfWork piece, StageNode stage, SpecAtGate? spec)
    {
        string key = piece.CardKey;

        (Action Run, string? ToolTip) what = offer.Action switch
        {
            StageAction.OpenSpec => (() => Run(spec, _actions.OpenSpec), ProjectViewModel.ViewSpecToolTip),
            StageAction.AcceptSpec => (() => Run(spec, _actions.AcceptSpec), ProjectViewModel.AcceptSpecToolTip),
            StageAction.VerifyWithHoldouts => (() => _actions.VerifyWithHoldouts(key),
                $"Create a verifier card for {piece.Workstream}: it runs the holdout scenarios and reports only a verdict"),
            StageAction.CheckNow => (() => _actions.CheckNow?.Invoke(key),
                $"Take the next step of {piece.Workstream}'s independent check now, and say what was done"),
            StageAction.Focus => (() => _actions.Focus(key), "Bring its terminal forward"),
            StageAction.Start => (() => _actions.Start(key), $"Start {piece.Workstream}"),
            StageAction.Stop => (() => _actions.Stop(key), $"Ask {piece.Workstream} to write its handover and stop"),
            StageAction.OpenRecord when _actions.ShowRecords is { } show => (() => show(piece, stage.Name),
                $"Show {stage.RecordName} in the Records window"),
            StageAction.OpenRecord => (() => _actions.OpenPath(stage.RecordFile!), stage.RecordFile),
            _ when _actions.ShowRecords is { } show => (() => show(piece, null),
                "Show its records: each stage's document, what it is for and where it stands"),
            _ => (() => _actions.OpenPath(piece.RecordsFolder!), piece.RecordsFolder),
        };

        // A button that cannot run is shown disabled with its own reason, never enabled to do nothing (1.1e AC 6a).
        string? why = offer.IsEnabled && offer.Action != StageAction.OpenRecords && offer.Action != StageAction.OpenRecord
            ? _actions.WhyNot?.Invoke(key, offer.Action)
            : null;

        bool isEnabled = offer.IsEnabled && why is null;
        string? reason = offer.DisabledReason ?? why;

        // In a running project the project decides what runs: Start is the owner's override, asked about as before (item 5).
        if (offer.Action == StageAction.Start && _actions.WhoStarts?.Invoke(key) is { } run)
        {
            return new PieceActionViewModel(WhoStarts.StartAnywayLabel, what.Run, isEnabled,
                reason ?? $"{run.Line ?? "Its project is running and decides what runs."} Start it yourself instead: you are asked first.");
        }

        return new PieceActionViewModel(offer.Label, what.Run, isEnabled, reason ?? what.ToolTip)
        {
            Note = !isEnabled && offer.Action == StageAction.VerifyWithHoldouts ? reason : null,
        };
    }

    /// <summary>The Start again buttons of the verifier cards whose start failed.</summary>
    // A verifier card has no box of its own (AC 13). Theseus starts one as it makes it, so its subject's
    // box and Verify stage offer it only when that start failed, with the card's own Start.
    public List<PieceActionViewModel> VerifierStarts(PieceOfWork piece) =>
    [
        .. piece.PendingVerifiers.Where(VerifierCards.NeedsAStart).Select(verifier =>
            new PieceActionViewModel(
                $"Start {verifier.Title} again", () => StartVerifier(verifier.Key), verifier.CanStart,
                verifier.CanStart
                    ? $"{VerifierCards.NotRunning(verifier)} Start it again: it runs the holdout scenarios against {piece.Workstream}. "
                      + Theseus.Model.Launching.StartModeChoice.VerifierTooltip
                    : $"{verifier.Title} cannot be started from the board now")),
    ];

    // A verifier is started by the shell's own start for one, not the card's Start, which in a stopped project starts the
    // whole project (review of the auto-start).
    private void StartVerifier(string key) => (_actions.StartVerifier ?? _actions.Start)(key);

    private static void Run(SpecAtGate? spec, Action<SpecAtGate> action)
    {
        if (spec is not null)
        {
            action(spec);
        }
    }

    /// <summary>Open records, disabled with its reason when the piece has no records folder.</summary>
    public PieceActionViewModel OpenRecords(PieceOfWork piece) =>
        piece.RecordsFolder is { } folder
            ? new PieceActionViewModel("Open records", () => (_actions.ShowRecords ?? ((_, _) => _actions.OpenPath(folder)))(piece, null),
                toolTip: "Show its records: each stage's document, what it is for and where it stands")
            : new PieceActionViewModel("Open records", () => { }, false, "No records folder in the project yet");
}
