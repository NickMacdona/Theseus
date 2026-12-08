namespace Theseus.Model.Projects;

/// <summary>A change a project would not make: why, and what it was about.</summary>
/// <param name="Kind">Why.</param>
public sealed record ProjectRefusal(ProjectRefusalKind Kind)
{
    /// <summary>The objective, by number.</summary>
    public string? Objective { get; init; }

    /// <summary>The phase, by number.</summary>
    public int? Phase { get; init; }

    /// <summary>The criterion's place in its objective, from 1.</summary>
    public int? Criterion { get; init; }

    /// <summary>The text concerned: a criterion as shown, a waiting entry, a question, or why the file does not read.</summary>
    public string? Text { get; init; }

    /// <summary>The owner's answer, for a question already answered.</summary>
    public string? Answer { get; init; }
}
