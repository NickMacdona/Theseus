using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Model.Duties.UseCases;

/// <summary>
/// The cards of one project that a full stop or a close acts on: those its pieces of work name, and the others that carry
/// its name, such as its verifier cards.
/// </summary>
public sealed class ProjectStopScope
{
    private readonly Func<string, CardOnBoard?> _cardOf;
    private readonly DutyBook? _duties;

    /// <summary>Lists the members of one project.</summary>
    /// <param name="cardOf">The board card with a key, or null.</param>
    /// <param name="duties">The duties, or null when there are none.</param>
    /// <param name="named">The keys its pieces of work name.</param>
    /// <param name="others">The keys of its other cards, or null for none.</param>
    public ProjectStopScope(Func<string, CardOnBoard?> cardOf, DutyBook? duties, IReadOnlyList<string> named, IReadOnlyList<string>? others)
    {
        _cardOf = cardOf;
        _duties = duties;
        Keys = [.. named.Concat(others ?? []).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Every member's key, each once.</summary>
    public IReadOnlyList<string> Keys { get; }

    /// <summary>The members on the board, as a confirmation lists them; running when its stop plan names it.</summary>
    public List<ProjectCloseCard> Cards(IReadOnlyList<string> running) =>
    [
        .. OnBoard().Select(card => new ProjectCloseCard(card.Key, card.Title,
            card.HasSession || running.Contains(card.Key, StringComparer.OrdinalIgnoreCase), card.IsArchived)),
    ];

    /// <summary>The members with a session open that the project's own Stop does not cover.</summary>
    public List<string> RunningOutside(IReadOnlyList<string> covered) =>
    [
        .. Keys.Where(key => !covered.Contains(key, StringComparer.OrdinalIgnoreCase))
            .Where(key => _cardOf(key) is { HasSession: true }),
    ];

    /// <summary>Whether any member has a session open.</summary>
    public bool AnyRunning => OnBoard().Any(card => card.HasSession);

    /// <summary>The members' live duties that are not paused.</summary>
    public List<Duty> DutiesToPause() =>
        _duties is null
            ? []
            : [.. _duties.Live.Where(duty => !duty.IsPaused && Keys.Contains(duty.Card, StringComparer.OrdinalIgnoreCase))];

    private IEnumerable<CardOnBoard> OnBoard() => Keys.Select(_cardOf).OfType<CardOnBoard>();
}
