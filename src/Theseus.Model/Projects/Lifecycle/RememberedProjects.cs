using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// <c>project-members.json</c>: which card was in which project when the projects were last read, so a start in the
/// first moment after launch, before this run's first read lands, still opens a project's card in the project's window
///. Membership is read from the project files; this is only the last reading of them.
/// Kept in Theseus's data folder; an unreadable file reads as no members, which opens cards where they would open with
/// no projects.
/// </summary>
public sealed class RememberedProjects
{
    private readonly JsonDocumentStore<Dictionary<string, ProjectMember>> _store;

    /// <summary>Creates a store over a file.</summary>
    public RememberedProjects(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<Dictionary<string, ProjectMember>>(filePath, "the remembered project members", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where the members are kept.</summary>
    public string FilePath { get; }

    /// <summary>The members last remembered.</summary>
    public ProjectMembers Load() =>
        _store.Load() is { } members
            ? ProjectMembers.Remembered(members)
            : ProjectMembers.None;

    /// <summary>Remembers these members, replacing the last.</summary>
    public bool Remember(ProjectMembers members)
    {
        ArgumentNullException.ThrowIfNull(members);

        Dictionary<string, ProjectMember> ordered = members.ByCard
            .OrderBy(member => member.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(member => member.Key, member => member.Value);

        return _store.Save(ordered);
    }
}
