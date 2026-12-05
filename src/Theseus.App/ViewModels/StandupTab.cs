namespace Theseus.App.ViewModels;

/// <summary>A tab of the standup window: All, one project, or Summary.</summary>
public sealed class StandupTab : ObservableObject
{
    private bool _isSelected;

    /// <summary>Creates a tab.</summary>
    /// <param name="label">What the tab says.</param>
    /// <param name="project">The project it shows; null for All and Summary.</param>
    /// <param name="isSummary">Whether it shows the summary alone.</param>
    public StandupTab(string label, string? project, bool isSummary)
    {
        Label = label;
        Project = project;
        IsSummary = isSummary;
    }

    /// <summary>What the tab says.</summary>
    public string Label { get; }

    /// <summary>The project it shows, by name; null for All, Summary, and the cards in no project.</summary>
    public string? Project { get; }

    /// <summary>Whether it shows the summary alone.</summary>
    public bool IsSummary { get; }

    /// <summary>Whether it is All.</summary>
    public bool IsAll => Project is null && !IsSummary && Label == StandupViewModel.AllLabel;

    /// <summary>Whether it is shown.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
