namespace Theseus.Model.Reporting;

/// <summary>An objective as the project file has it now.</summary>
/// <param name="Number">Its number, such as 0.3.</param>
/// <param name="Title">Its title.</param>
/// <param name="Ticked">Criteria ticked.</param>
/// <param name="Total">Criteria in all.</param>
public sealed record StandupObjective(string Number, string Title, int Ticked, int Total)
{
    /// <summary>Whether every criterion is ticked.</summary>
    public bool IsMet => Total > 0 && Ticked == Total;
}
