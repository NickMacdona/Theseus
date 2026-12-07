using Theseus.Model.Domain;
using Theseus.Model.Settings;
using Theseus.Model.Terminal;

namespace Theseus.Infrastructure.Persistence.Migrations;

/// <summary>
/// The one-off tidy of the board's grid that the owner agreed ("Option A"): Paused stops
/// being a column and becomes a mark on the card, Testing becomes Review, Done starts folded, and
/// rows that held a card or two merge. Run once, recorded by <see cref="TheseusSettings.BoardRevision"/>,
/// so a row added back later under an old name stays.
/// </summary>
public sealed class BoardTidy
{
    /// <summary>The revision this tidy brings a board to.</summary>
    public const int Revision = 3;

    /// <summary>The revision of the grid tidy itself; revision 3 only keeps renamed areas' windows.</summary>
    private const int GridRevision = 2;

    private const string PausedLane = "Paused";

    private static readonly Dictionary<string, string> LaneNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Testing"] = "Review",
    };

    private static readonly Dictionary<string, string> AreaNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Research"] = "Research & spikes",
        ["Spikes"] = "Research & spikes",
        ["Admin Tasks"] = "Support & admin",
        ["Support"] = "Support & admin",
        ["Side Project"] = "Side projects",
    };

    /// <summary>Whether this board has still to be tidied.</summary>
    public bool IsNeeded(TheseusSettings settings) => settings.BoardRevision < Revision;

    /// <summary>
    /// The tidied settings and board entries. A card in the Paused column is marked paused and goes
    /// back to In progress if it has ever run, or to the first stage if it has not, since the column
    /// recorded nothing about where it was up to.
    /// </summary>
    public (TheseusSettings Settings, IReadOnlyList<WorkstreamSidecar> Sidecars) Apply(
        TheseusSettings settings, IReadOnlyList<WorkstreamSidecar> sidecars)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(sidecars);

        if (settings.BoardRevision >= GridRevision)
        {
            return (KeepingWindows(settings), sidecars);
        }

        List<string> lanes = settings.Lanes
            .Where(lane => !Same(lane, PausedLane))
            .Select(lane => Rename(LaneNames, lane))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<string> areas = settings.Areas
            .Select(area => Rename(AreaNames, area))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string first = lanes.FirstOrDefault() ?? string.Empty;
        string started = lanes.FirstOrDefault(lane => Same(lane, "In progress")) ?? first;

        List<WorkstreamSidecar> tidied = sidecars.Select(sidecar =>
        {
            string? area = sidecar.Area is null ? null : Rename(AreaNames, sidecar.Area);

            if (Same(sidecar.Column, PausedLane))
            {
                return sidecar with
                {
                    Column = sidecar.LastSessionId is null ? first : started,
                    IsPaused = true,
                    Area = area,
                };
            }

            return sidecar with { Column = Rename(LaneNames, sidecar.Column), Area = area };
        }).ToList();

        string? done = lanes.FirstOrDefault(lane => Same(lane, "Done"));

        return (KeepingWindows(settings with
        {
            Lanes = lanes,
            Areas = areas,
            BoardRevision = Revision,
            CollapsedAreas = [.. settings.CollapsedAreas.Select(area => Rename(AreaNames, area))
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            CollapsedStages = [.. settings.CollapsedStages.Where(stage => !Same(stage, PausedLane))
                .Select(stage => Rename(LaneNames, stage))
                .Concat(done is null ? [] : [done])
                .Distinct(StringComparer.OrdinalIgnoreCase)],
        }), tidied);
    }

    /// <summary>
    /// Points each renamed area at the window its first old name used, since a window takes its name
    /// from the area and running sessions cannot move: without this, "Side projects" opened beside
    /// the "Side Project" window rather than in it.
    /// </summary>
    private static TheseusSettings KeepingWindows(TheseusSettings settings)
    {
        Dictionary<string, string> windows = new Dictionary<string, string>(settings.AreaWindows, StringComparer.OrdinalIgnoreCase);

        foreach ((string? old, string? renamed) in AreaNames)
        {
            if (settings.Areas.Contains(renamed, StringComparer.OrdinalIgnoreCase))
            {
                windows.TryAdd(renamed, WindowGroupName.Sanitise(old));
            }
        }

        return settings with { AreaWindows = windows, BoardRevision = Revision };
    }

    private static string Rename(Dictionary<string, string> names, string name) =>
        names.TryGetValue(name.Trim(), out string? renamed) ? renamed : name;

    private static bool Same(string? left, string right) =>
        string.Equals(left?.Trim(), right, StringComparison.OrdinalIgnoreCase);
}
