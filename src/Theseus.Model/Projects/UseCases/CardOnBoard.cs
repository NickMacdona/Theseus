using Theseus.Model.Domain;

namespace Theseus.Model.Projects.UseCases;

/// <summary>A card as the board shows it at this moment, for a project's start, stop and close.</summary>
/// <param name="Workstream">Its workstream.</param>
/// <param name="HasSession">Whether a session is open on it.</param>
public sealed record CardOnBoard(Workstream Workstream, bool HasSession)
{
    /// <summary>Its key.</summary>
    public string Key => Workstream.Key;

    /// <summary>Its title.</summary>
    public string Title => Workstream.Title;

    /// <summary>Whether it is archived.</summary>
    public bool IsArchived => Workstream.IsArchived;

    /// <summary>The session it last ran, or null.</summary>
    public string? LastSessionId => Workstream.LastSessionId;
}
