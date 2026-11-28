namespace Theseus.App.ViewModels;

/// <summary>One choice in a filter-bar list: what it is called, and the value it stands for (null for "All").</summary>
/// <param name="Label">What the list shows.</param>
/// <param name="Value">What the query is given.</param>
public sealed record TimeOption<T>(string Label, T Value)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}
