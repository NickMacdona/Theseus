namespace Theseus.Model.Projects;

/// <summary>What a project decided about a change asked of it: the change to make, or why it would not.</summary>
/// <typeparam name="TChange">The kind of change.</typeparam>
public sealed record ProjectDecision<TChange>
    where TChange : class
{
    /// <summary>The project makes the change.</summary>
    public ProjectDecision(TChange change) => Change = change ?? throw new ArgumentNullException(nameof(change));

    /// <summary>The project would not make it.</summary>
    public ProjectDecision(ProjectRefusal refusal) => Refusal = refusal ?? throw new ArgumentNullException(nameof(refusal));

    /// <summary>The change to make, or null when refused.</summary>
    public TChange? Change { get; }

    /// <summary>Why it would not, or null when made.</summary>
    public ProjectRefusal? Refusal { get; }

    /// <summary>The change, or <see cref="ProjectEditRefusedException"/> carrying the refusal.</summary>
    public TChange OrRefuse() => Change ?? throw new ProjectEditRefusedException(Refusal!);
}
