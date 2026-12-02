namespace Theseus.Model.Reporting;

/// <summary>
/// A card as the standup needs it, gathered by the app from the board, the project file, the card's folders and GitHub, so
/// the builder stays arithmetic.
/// </summary>
/// <param name="Key">The card's key.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Project">Its project's name, or null.</param>
/// <param name="JiraKeys">The Jira keys the card carries.</param>
public sealed record StandupCard(string Key, string Title, string? Project, IReadOnlyList<string> JiraKeys)
{
    /// <summary>Its piece's slug in its project, or null.</summary>
    public string? Slug { get; init; }

    /// <summary>The objective its piece serves, or null.</summary>
    public StandupObjective? Objective { get; init; }

    /// <summary>The stage the board shows for its piece, such as "Fix", or null.</summary>
    public string? Stage { get; init; }

    /// <summary>Whether its session is running, stopped, paused or ended, as the board says; null when it never ran.</summary>
    public string? State { get; init; }

    /// <summary>The pipeline files its piece has, with when each was created.</summary>
    public IReadOnlyList<(string Name, DateTimeOffset Created)> Artefacts { get; init; } = [];

    /// <summary>What happened to each of its branches in the span.</summary>
    public IReadOnlyList<BranchMovement> Branches { get; init; } = [];

    /// <summary>Each pull request's state as the card shows it, by number; a number left out has its state not read.</summary>
    public IReadOnlyDictionary<string, string> PullRequestStates { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether GitHub answered for the card's repo only that it does not show it without a token.</summary>
    public bool GitHubNeedsToken { get; init; }

    /// <summary>The question it waits on the owner for, or null.</summary>
    public string? Question { get; init; }
}
