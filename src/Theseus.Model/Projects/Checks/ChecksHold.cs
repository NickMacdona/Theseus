using Theseus.Model.Domain;

namespace Theseus.Model.Projects;

/// <summary>
/// What keeps Theseus from starting a building card's review and tests: said in plain words naming the card or its
/// project, with what lifts it when the owner can. Theseus never lifts the owner's hold itself.
/// </summary>
/// <param name="CardKey">The building card's key, which names it when it is not on the board.</param>
public sealed record ChecksHold(string CardKey)
{
    /// <summary>Whether this Theseus starts review and tests itself; a window built by a test or a tool does not.</summary>
    public bool RunsChecksItself { get; init; }

    /// <summary>Why Theseus cannot start sessions on this machine, or null when it can.</summary>
    public string? CannotLaunch { get; init; }

    /// <summary>The building card as the board holds it, or null when it is not on the board.</summary>
    public Workstream? Card { get; init; }

    /// <summary>The title of the card that paused it, when another did.</summary>
    public string? PausedByTitle { get; init; }

    /// <summary>Whether the owner stopped the card by hand while its project ran.</summary>
    public bool StoppedByOwner { get; init; }

    /// <summary>The title of the card's project.</summary>
    public string? ProjectTitle { get; init; }

    /// <summary>Whether the owner stopped the card's project.</summary>
    public bool ProjectStopped { get; init; }

    /// <summary>Why its review and tests cannot start now, or null when nothing holds them.</summary>
    public string? Reason
    {
        get
        {
            if (!RunsChecksItself)
            {
                return "This window of Theseus does not start review and tests.";
            }

            if (CannotLaunch is { } cannot)
            {
                return $"Theseus cannot start sessions: {cannot}";
            }

            if (Card is not { } card)
            {
                return $"{CardKey} is not on the board.";
            }

            return OwnerHold ?? (card.Project is null ? $"{card.Title} is in no project." : null);
        }
    }

    /// <summary>
    /// The part of <see cref="Reason"/> the owner chose and can lift: the card archived, blocked, paused or stopped, or its
    /// project stopped. While it stands, a pass with nothing running waits on him and is not stalled. Null otherwise.
    /// </summary>
    public string? OwnerHold => Card is not { } card ? null
        : CardHold(card) ?? (ProjectStopped ? $"{ProjectTitle ?? card.Project} is stopped: let the project run, then Start again." : null);

    private string? CardHold(Workstream card) =>
        card.IsArchived ? $"{card.Title} is archived: restore it, then Start again."
        : card.IsBlocked ? $"{card.Title} is marked blocked: unblock it, then Start again."
        : card.PausedBy is { } by
            ? $"{card.Title} was paused by {PausedByTitle ?? by}{(card.PauseReason is { } why ? $" ({why})" : string.Empty)}: resume it, then Start again."
        : card.IsPaused ? $"{card.Title} is paused: resume it, then Start again."
        : StoppedByOwner ? $"{card.Title} is stopped: let it run by starting it, then Start again."
        : null;
}
