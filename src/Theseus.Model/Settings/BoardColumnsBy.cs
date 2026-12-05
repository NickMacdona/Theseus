namespace Theseus.Model.Settings;

/// <summary>What the board's columns show.</summary>
public enum BoardColumnsBy
{
    /// <summary>How far along the work is: the configured stages. Cards can be dragged between them.</summary>
    Stage,

    /// <summary>What each session is doing right now: needs you, working, idle, not running, done.</summary>
    SessionState,
}
