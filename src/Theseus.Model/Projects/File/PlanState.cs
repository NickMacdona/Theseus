namespace Theseus.Model.Projects;

/// <summary>
/// Where a phase or an objective stands, as project.md writes it at the end of its heading: <c>(Done)</c>,
/// <c>(Under way)</c>, <c>(Next)</c> or <c>(Later)</c>. Theseus shows what the file says and never works it out.
/// </summary>
/// <param name="Word">The word as the heading writes it.</param>
public sealed record PlanState(string Word)
{
    /// <summary>Accepted by the owner.</summary>
    public static PlanState Done { get; } = new PlanState("Done");

    /// <summary>Being worked on now.</summary>
    public static PlanState UnderWay { get; } = new PlanState("Under way");

    /// <summary>Comes after what is under way.</summary>
    public static PlanState Next { get; } = new PlanState("Next");

    /// <summary>Planned, not soon.</summary>
    public static PlanState Later { get; } = new PlanState("Later");

    /// <summary>Every state, as a plan reads top to bottom: Done first, Later last.</summary>
    public static IReadOnlyList<PlanState> All { get; } = [Done, UnderWay, Next, Later];

    /// <summary>The heading's suffix, such as " (Under way)".</summary>
    public string Suffix => $" ({Word})";

    /// <inheritdoc />
    public override string ToString() => Word;
}
