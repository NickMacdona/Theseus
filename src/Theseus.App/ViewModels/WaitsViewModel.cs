namespace Theseus.App.ViewModels;

/// <summary>
/// The Waits window (1.6b, spec accepted 2026-11-28): today's questions, each with its answers on its own row; those
/// asked for a later phase under a folded Later; and what others settle under Waiting on others. A list of questions, not
/// of items, so it has no ticks and no command bar: each question needs its own answer (Nigel, 2026-11-27).
/// </summary>
/// <param name="ProjectTitle">The project's title.</param>
/// <param name="Today">What the owner is asked now.</param>
/// <param name="Later">What is asked for a later phase, each with its answers, so one can be settled early.</param>
/// <param name="Others">What someone else settles, said as theirs.</param>
public sealed record WaitsViewModel(
    string ProjectTitle,
    IReadOnlyList<WaitItemViewModel> Today,
    IReadOnlyList<WaitItemViewModel> Later,
    IReadOnlyList<WaitItemViewModel> Others)
{
    /// <summary>The window's title.</summary>
    public string Title => $"Waits: {ProjectTitle}";

    /// <summary>What heads the list: how many questions wait, or that none does.</summary>
    public string Intro => Today.Count switch
    {
        0 => "Nothing needs you now.",
        1 => "One question needs your answer. Each button says what it does.",
        _ => $"{Today.Count} questions need your answer. Each button says what it does.",
    };

    /// <summary>Whether anything is asked now.</summary>
    public bool HasToday => Today.Count > 0;

    /// <summary>"Later (3)", the folded heading.</summary>
    public string LaterHeading => $"Later ({Later.Count})";

    /// <summary>Whether anything is asked for later.</summary>
    public bool HasLater => Later.Count > 0;

    /// <summary>Whether Later starts unfolded: opened from a phase's held line, it shows what was asked for.</summary>
    public bool IsLaterOpen { get; init; }

    /// <summary>"Waiting on others (2)".</summary>
    public string OthersHeading => $"Waiting on others ({Others.Count})";

    /// <summary>Whether anything waits on others.</summary>
    public bool HasOthers => Others.Count > 0;
}
