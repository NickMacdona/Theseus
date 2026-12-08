namespace Theseus.Model.Kanban;

/// <summary>How much of a card All projects shows.</summary>
public enum KanbanCardSize
{
    /// <summary>Its title line, with its session mark.</summary>
    Collapsed,

    /// <summary>Its face: kind, title, status, who acts, session, links and buttons.</summary>
    Expanded,

    /// <summary>Its face, with its objective, stages, what its session is doing and who it waits on.</summary>
    AllDetails,
}
