using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// Where the owner is in a project view: what is selected, which states the filter shows, what is folded, which
/// objective is highlighted and which boxes the board's search matches. A refresh changes none of it.
/// </summary>
internal sealed class ProjectViewPosition
{
    private readonly ISettingsStore _settings;
    private readonly string _project;

    /// <summary>Starts where the owner left the project: its folds as remembered, nothing selected or filtered.</summary>
    public ProjectViewPosition(ISettingsStore settings, string project)
    {
        _settings = settings;
        _project = project;
        Folds = settings.Read().ViewFolds.GetValueOrDefault(PieceFolds.KeyFor(project)) ?? [];
    }

    /// <summary>The selected box, stage or heading, or null.</summary>
    public object? Selection { get; set; }

    /// <summary>The states the filter shows; empty shows everything.</summary>
    public HashSet<StageNodeState> Filter { get; set; } = [];

    /// <summary>What is folded and open, as remembered.</summary>
    public IReadOnlyList<string> Folds { get; private set; }

    /// <summary>The objective highlighted, by number, or null.</summary>
    public string? HighlightedObjective { get; set; }

    /// <summary>The boxes the board's search matches.</summary>
    public HashSet<PieceNodeViewModel> SearchHits { get; set; } = [];

    /// <summary>Remembers what is folded, for this project, across restarts.</summary>
    public void RememberFolds(IReadOnlyList<string> folds)
    {
        Folds = folds;

        TheseusSettings settings = _settings.Read();
        Dictionary<string, IReadOnlyList<string>> views = new Dictionary<string, IReadOnlyList<string>>(settings.ViewFolds)
        {
            [PieceFolds.KeyFor(_project)] = folds,
        };

        _settings.Write(settings with { ViewFolds = views });
    }
}
