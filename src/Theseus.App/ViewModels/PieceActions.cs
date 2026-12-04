using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>The buttons of a piece's box and stages, each running what the shell runs for its card.</summary>
public sealed class PieceActions
{
    private readonly IProjectCommands _actions;

    /// <summary>Makes the buttons of one project view's boxes.</summary>
    public PieceActions(IProjectCommands actions)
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
            StageAction.Focus => (() => _actions.Focus(key), "Bring its terminal forward"),
            StageAction.Start => (() => _actions.Start(key), $"Start {piece.Workstream}"),
            StageAction.Stop => (() => _actions.Stop(key), $"Ask {piece.Workstream} to write its handover and stop"),
            StageAction.OpenRecord when ShowsRecords => (() => _actions.ShowRecords(piece, stage.Name),
                $"Show {stage.RecordName} in the Records window"),
            StageAction.OpenRecord => (() => _actions.OpenPath(stage.RecordFile!), stage.RecordFile),
            _ when ShowsRecords => (() => _actions.ShowRecords(piece, null),
                "Show its records: each stage's document, what it is for and where it stands"),
            _ => (() => _actions.OpenPath(piece.RecordsFolder!), piece.RecordsFolder),
        };

        // A button that cannot run is shown disabled with its own reason, never enabled to do nothing (1.1e AC 6a).
        string? why = offer.IsEnabled && offer.Action != StageAction.OpenRecords && offer.Action != StageAction.OpenRecord
            ? _actions.WhyNotFor(key, offer.Action)
            : null;

        bool isEnabled = offer.IsEnabled && why is null;
        string? reason = offer.DisabledReason ?? why;

        // In a running project the project decides what runs: Start is the owner's override, asked about as before (item 5).
        if (offer.Action == StageAction.Start && _actions.WhoStarts(key) is { } run)
        {
            return new PieceActionViewModel(WhoStarts.StartAnywayLabel, what.Run, isEnabled,
                reason ?? $"{run.Line ?? "Its project is running and decides what runs."} Start it yourself instead: you are asked first.");
        }

        return new PieceActionViewModel(offer.Label, what.Run, isEnabled, reason ?? what.ToolTip);
    }

    // Without a Records window the records are opened where they are.
    private bool ShowsRecords => _actions.WhyNot(ProjectCommand.ShowRecords) is null;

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
            ? new PieceActionViewModel("Open records", () =>
                {
                    if (ShowsRecords)
                    {
                        _actions.ShowRecords(piece, null);
                    }
                    else
                    {
                        _actions.OpenPath(folder);
                    }
                },
                toolTip: "Show its records: each stage's document, what it is for and where it stands")
            : new PieceActionViewModel("Open records", () => { }, false, "No records folder in the project yet");
}
