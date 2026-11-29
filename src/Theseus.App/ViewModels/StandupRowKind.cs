namespace Theseus.App.ViewModels;

/// <summary>What a row of the standup window is, which sets how it is drawn.</summary>
public enum StandupRowKind
{
    /// <summary>What the records cannot say for the span.</summary>
    Notice,

    /// <summary>A project's heading.</summary>
    Project,

    /// <summary>"Not on a work item", or "Summary".</summary>
    Section,

    /// <summary>An item's heading.</summary>
    Item,

    /// <summary>An item's Now or objective line.</summary>
    Status,

    /// <summary>One movement.</summary>
    Line,

    /// <summary>A project's progress.</summary>
    Summary,
}
