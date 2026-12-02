using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// <c>project-members.json</c>: which card was in which project when the projects were last read, so a start in the
/// first moment after launch, before this run's first read lands, still opens a project's card in the project's window
/// (1.1 PR 3 review, item 2). Membership is read from the project files (1.1c); this is only the last reading of them.
/// Kept in Theseus's data folder; an unreadable file reads as no members, which opens cards where they would open with
/// no projects.
/// </summary>
public sealed class RememberedProjects
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public RememberedProjects(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the remembered project members", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where the members are kept.</summary>
    public string FilePath { get; }

    /// <summary>The members last remembered.</summary>
    public ProjectMembers Load() =>
        _file.Open(text => JsonSerializer.Deserialize<Dictionary<string, ProjectMember>>(text, TheseusJson.Readable)) is { } members
            ? ProjectMembers.Remembered(members)
            : ProjectMembers.None;

    /// <summary>Remembers these members, replacing the last.</summary>
    public bool Remember(ProjectMembers members)
    {
        ArgumentNullException.ThrowIfNull(members);

        Dictionary<string, ProjectMember> ordered = members.ByCard
            .OrderBy(member => member.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(member => member.Key, member => member.Value);

        return _file.Write(JsonSerializer.Serialize(ordered, TheseusJson.Readable));
    }
}
