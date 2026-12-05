using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Settings;

namespace Theseus.Infrastructure.Persistence.Migrations;

/// <summary>
/// The board's data migrations: 1 splits its single row of lanes into stages and areas, 2 tidies the grid as
/// <see cref="BoardTidy"/> describes, and 3 copies each card's order out of its plan file into the board's record of it.
/// Each moves nothing: every card keeps a place, and the settings written can be edited afterwards like any other.
/// </summary>
public sealed class BoardMigrations
{
    private readonly ISettingsStore _settings;
    private readonly IBoardRepository _board;
    private readonly ISessionPlanFiles _plans;
    private readonly BoardTidy _tidy = new();

    /// <summary>Creates the migrations over the stores they change.</summary>
    public BoardMigrations(ISettingsStore settings, IBoardRepository board, ISessionPlanFiles plans)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(plans);

        _settings = settings;
        _board = board;
        _plans = plans;
    }

    /// <summary>Splits the board if it has not been split, and says whether it did.</summary>
    public bool Split()
    {
        TheseusSettings current = _settings.Read();

        if (!BoardSplit.IsNeeded(current.Lanes, current.Areas))
        {
            return false;
        }

        (IReadOnlyList<string>? stages, IReadOnlyList<string>? areas) = BoardSplit.Split(current.Lanes);

        TheseusLog.Information("Splitting the board into {Stages} stage(s) and {Areas} area(s)",
            stages.Count, areas.Count);

        // The cards first, so that if writing the settings fails the cards still know where they are. The other way
        // round leaves a two-axis board full of cards that only know one axis.
        List<WorkstreamSidecar> sidecars = _board.Read().ToList();
        IReadOnlyList<string> keys = _plans.Keys();

        for (int index = 0; index < sidecars.Count; index++)
        {
            (string? stage, string? area) = BoardSplit.Place(sidecars[index].Column, areas);

            sidecars[index] = sidecars[index] with { Column = stage, Area = area };
        }

        foreach (string? key in keys.Where(key => !sidecars.Any(sidecar =>
                     string.Equals(sidecar.Key, key, StringComparison.OrdinalIgnoreCase))))
        {
            TheseusLog.Debug("Workstream {Key} had no board entry, so it takes the first cell", key);
        }

        _board.Write(sidecars);
        _settings.Write(current with { Lanes = stages, Areas = areas });

        return true;
    }

    /// <summary>Tidies the grid if it has not been tidied, and says whether it did.</summary>
    public bool Tidy()
    {
        TheseusSettings current = _settings.Read();

        if (!_tidy.IsNeeded(current))
        {
            return false;
        }

        (TheseusSettings? tidied, IReadOnlyList<WorkstreamSidecar>? sidecars) = _tidy.Apply(current, _board.Read());

        TheseusLog.Information("Tidying the board: stages {Stages}, areas {Areas}, {Paused} card(s) marked paused",
            string.Join(", ", tidied.Lanes), string.Join(", ", tidied.Areas), sidecars.Count(sidecar => sidecar.IsPaused));

        // The cards first, as in the split: a card that knows its new place on a board still showing the old columns
        // is put right by the next start, and the other way round is not.
        _board.Write(sidecars);
        _settings.Write(tidied);

        return true;
    }

    /// <summary>
    /// Copies each plan's order into the board entry for its card, where the board keeps it from now on, and says whether
    /// any entry lacked one. A card with no entry yet reads its order from its plan until the board first saves it.
    /// </summary>
    public bool OrderOutOfPlans()
    {
        List<WorkstreamSidecar> sidecars = _board.Read().ToList();
        int copied = 0;

        foreach (string key in _plans.Keys())
        {
            if (_plans.TryRead(key) is not { } plan)
            {
                continue;
            }

            int index = sidecars.FindIndex(sidecar => string.Equals(sidecar.Key, key, StringComparison.OrdinalIgnoreCase));

            if (index >= 0 && sidecars[index].Order is null)
            {
                sidecars[index] = sidecars[index] with { Order = plan.Order };
                copied++;
            }
        }

        if (copied == 0)
        {
            return false;
        }

        TheseusLog.Information("Moving the order of {Count} card(s) out of their plan files onto the board", copied);
        _board.Write(sidecars);

        return true;
    }
}
