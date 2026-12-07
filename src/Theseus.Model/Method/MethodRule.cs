namespace Theseus.Model.Method;

/// <summary>One rule of the method, with its reason.</summary>
/// <param name="Rule">The rule, in a sentence.</param>
/// <param name="Reason">Why it holds and how it is kept, as Markdown; empty when the file gives none.</param>
/// <param name="LearntFrom">What it was learnt from, as the file cites it, without its brackets; null when it cites nothing.</param>
/// <param name="Source">Where it is written.</param>
public sealed record MethodRule(string Rule, string Reason, string? LearntFrom, MethodSource Source)
{
    /// <summary>A line the file puts between this rule and the one before, such as "Further rules for unattended runs:".</summary>
    public string? Preamble { get; init; }
}
