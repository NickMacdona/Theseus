using Theseus.Model.Domain;
using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>
/// Where each card is in the projects: where a table names it; for a verifier no table names, where the card it reports
/// back to is; and for a Review or Tests card, where the step it checks is.
/// </summary>
public sealed class CardPlaces
{
    private readonly Dictionary<string, string> _subjects;
    private readonly Func<string, string?> _checksFor;

    /// <summary>Reads the places from the members and the links.</summary>
    /// <param name="members">Every project's members.</param>
    /// <param name="links">Every link; a verifier's report-back link names its subject.</param>
    /// <param name="checksFor">The building card a Review or Tests card checks, by its key; null for none.</param>
    public CardPlaces(ProjectMembers members, IEnumerable<Link> links, Func<string, string?>? checksFor = null)
    {
        _checksFor = checksFor ?? (_ => null);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(links);

        Members = members;
        _subjects = links.Where(link => link.Kind == LinkKind.ReportsBack)
            .GroupBy(link => link.From, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().To, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every project's members, as their tables name them.</summary>
    public ProjectMembers Members { get; }

    /// <summary>A card's place, or null when it is in no project.</summary>
    public ProjectMember? Of(string cardKey, WorkstreamRole role) =>
        Members.Of(cardKey)
        ?? (role == WorkstreamRole.Verifier && _subjects.TryGetValue(cardKey, out string? subject) ? Members.Of(subject) : null)
        ?? (role is WorkstreamRole.Reviewer or WorkstreamRole.Tester && _checksFor(cardKey) is { } builder ? Members.Of(builder) : null);

    /// <summary>A card with the project and slug of its place, or with none when it is in no project.</summary>
    public Workstream Placed(string cardKey, Workstream card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return Of(cardKey, card.Role) is { } member
            ? card with { Project = member.Project, Slug = member.Slug }
            : card with { Project = null, Slug = null };
    }

    /// <summary>The project a card is in, or null.</summary>
    public string? ProjectOf(PieceCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return Of(card.Key, card.Role)?.Project;
    }
}
