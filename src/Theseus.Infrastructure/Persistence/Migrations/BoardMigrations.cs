using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Settings;

namespace Theseus.Infrastructure.Persistence.Migrations;

/// <summary>
/// The board's two data migrations: 1 splits its single row of lanes into stages and areas, and 2 tidies the grid as
/// <see cref="BoardTidy"/> describes. Each moves nothing: every card keeps a place, and the settings written can be
/// edited afterwards like any other.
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
}
