using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Settings;

namespace Theseus.App.Features.Notes;

/// <summary>
/// Every workstream as the board assembles it, archived ones included, read from the plan files and
/// the board file rather than from the board's view models, so it can be read off the UI thread.
/// </summary>
internal sealed class PlanWorkstreams(IPlanStore plans, IBoardStore board, ISettingsStore settings)
{
    public IReadOnlyList<Workstream> Read()
    {
        Dictionary<string, SessionPlan> read = new(StringComparer.OrdinalIgnoreCase);

        foreach (string key in plans.Keys())
        {
            if (plans.TryRead(key) is { } plan)
            {
                read[key] = plan;
            }
        }

        TheseusSettings current = settings.Read();
        IReadOnlyList<string> lanes = BoardLanes.Sanitise(current.Lanes);
        IReadOnlyList<string> areas = BoardAreas.Sanitise(current.Areas);

        return [.. WorkstreamAssembler.Assemble(read, board.Read()).Select(workstream => workstream with
        {
            Column = BoardLanes.Resolve(workstream.Column, lanes),
            Area = BoardAreas.Resolve(workstream.Area, areas),
        })];
    }
}
