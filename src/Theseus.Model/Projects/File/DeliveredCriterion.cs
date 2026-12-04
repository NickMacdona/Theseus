namespace Theseus.Model.Projects;

/// <summary>A criterion a report delivered.</summary>
/// <param name="Objective">Its objective's number, such as 4.1.</param>
/// <param name="Place">Its place in the objective, from 1.</param>
public sealed record DeliveredCriterion(string Objective, int Place)
{
    /// <inheritdoc />
    public override string ToString() => $"{Objective}.{Place}";
}
