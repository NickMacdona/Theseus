using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>What keeps Theseus from starting a building card's review and tests, read from the board, the settings and the launcher.</summary>
/// <param name="board">The board.</param>
/// <param name="settings">The owner's stopped cards and projects.</param>
/// <param name="runsChecksItself">Whether this Theseus starts review and tests itself.</param>
/// <param name="cannotLaunch">Why Theseus cannot start sessions, or null when it can; asked only for the whole reason, since it looks on disk.</param>
/// <param name="projectTitle">A project's title from its name.</param>
public sealed class CheckHolds(BoardViewModel board, TheseusSettings settings, bool runsChecksItself, Func<string?> cannotLaunch,
    Func<string, string> projectTitle)
{
    /// <summary>What holds a building card's review and tests now, naming the card or its project, or null when nothing does.</summary>
    public string? Of(string builder) => (Hold(builder) with { CannotLaunch = cannotLaunch() }).Reason;

    /// <summary>What the owner holds a building card's review and tests by, or null when nothing he chose does.</summary>
    public string? OwnerOf(string builder) => Hold(builder).OwnerHold;

    private ChecksHold Hold(string builder)
    {
        Workstream? card = board.Card(builder)?.Workstream;

        return new ChecksHold(builder)
        {
            RunsChecksItself = runsChecksItself,
            Card = card,
            PausedByTitle = card?.PausedBy is { } by ? board.Card(by)?.Title : null,
            StoppedByOwner = settings.CardsStoppedByOwner.Contains(builder, StringComparer.OrdinalIgnoreCase),
            ProjectTitle = card?.Project is { } project ? projectTitle(project) : null,
            ProjectStopped = card?.Project is { } stopped && settings.ProjectRunStates.ContainsKey(stopped),
        };
    }
}
