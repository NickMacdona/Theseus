namespace Theseus.App.ViewModels;

/// <summary>
/// What a project view showed before a refresh, so that afterwards it tells the window only of the lists it replaced:
/// a list told of again is drawn again, and that would lose the focus and scroll inside it.
/// </summary>
internal sealed class ProjectViewRedraw
{
    private readonly ProjectViewModel _view;
    private readonly IReadOnlyList<WaitItemViewModel> _waits;
    private readonly IReadOnlyList<WaitItemViewModel> _others;
    private readonly IReadOnlyList<StateCountViewModel> _counts;
    private readonly IReadOnlyList<RoundViewModel> _rounds;
    private readonly IReadOnlyList<PieceNodeViewModel> _roots;
    private readonly IReadOnlyList<ProjectTabViewModel> _tabs;
    private readonly IReadOnlyList<PhaseHeadingViewModel> _phases;
    private readonly IReadOnlyList<ObjectiveHeadingViewModel> _unlisted;
    private readonly Theseus.Model.Projects.ProjectOverview? _overview;

    /// <summary>Notes what the view shows now.</summary>
    public ProjectViewRedraw(ProjectViewModel view)
    {
        _view = view;
        (_waits, _others, _counts, _rounds) = (view.Waits, view.OtherWaits, view.Counts, view.Rounds);
        (_roots, _tabs, _phases, _unlisted, _overview) = (view.Roots, view.Tabs, view.Phases, view.Unlisted, view.Overview);
    }

    /// <summary>Tells the window of every list replaced since, and of every line of text, which costs nothing to read again.</summary>
    public void Tell()
    {
        RaiseIf(_waits, _view.Waits, nameof(_view.Waits), nameof(_view.ShownWaits), nameof(_view.NoPieceWaits), nameof(_view.HasNoPieceWaits));
        RaiseIf(_others, _view.OtherWaits, nameof(_view.OtherWaits));
        RaiseIf(_counts, _view.Counts, nameof(_view.Counts));
        RaiseIf(_rounds, _view.Rounds, nameof(_view.Rounds), nameof(_view.ShownRounds));
        RaiseIf(_roots, _view.Roots, nameof(_view.Roots), nameof(_view.FlowRoots));
        RaiseIf(_tabs, _view.Tabs, nameof(_view.Tabs), nameof(_view.OpenTab), nameof(_view.ColourHex));
        RaiseIf(_phases, _view.Phases, nameof(_view.Phases), nameof(_view.ShownPhases));
        RaiseIf(_unlisted, _view.Unlisted, nameof(_view.Unlisted), nameof(_view.ShownUnlisted));

        if (_overview is null || !_overview.Phases.SequenceEqual(_view.Overview.Phases))
        {
            _view.RaiseEach(nameof(_view.PhaseStrip));
        }

        if (_overview is null || !_overview.Tallies.SequenceEqual(_view.Overview.Tallies))
        {
            _view.RaiseEach(nameof(_view.Tallies));
        }

        _view.RaiseEach(nameof(_view.Title), nameof(_view.Summary), nameof(_view.Overview), nameof(_view.Sentence), nameof(_view.ClearUpNotice),
            nameof(_view.LeadText), nameof(_view.FocusLeadCommand), nameof(_view.FocusLeadToolTip), nameof(_view.FocusLeadIconToolTip),
            nameof(_view.HasLead), nameof(_view.WaitsHeading), nameof(_view.HasWaits), nameof(_view.MoreWaitsText), nameof(_view.MoreWaitsName),
            nameof(_view.HasMoreWaits), nameof(_view.OthersText), nameof(_view.LeadWaitsText), nameof(_view.UnderwayText), nameof(_view.WaitingSpecs),
            nameof(_view.BackCommand), nameof(_view.UndoClearUpCommand), nameof(_view.DismissClearUpCommand),
            nameof(_view.MakeOverviewCommand), nameof(_view.AskOverviewProseCommand));
    }

    private void RaiseIf(object before, object after, params string[] names)
    {
        if (!ReferenceEquals(before, after))
        {
            _view.RaiseEach(names);
        }
    }
}
