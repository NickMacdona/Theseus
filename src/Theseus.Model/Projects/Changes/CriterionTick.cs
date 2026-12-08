namespace Theseus.Model.Projects;

/// <summary>A criterion ticked with its evidence, or unticked with none.</summary>
/// <param name="Objective">Its objective, by number.</param>
/// <param name="Index">Its place there, from 0.</param>
/// <param name="Text">Its text.</param>
/// <param name="Ticked">Whether it is ticked.</param>
/// <param name="Evidence">What shows it is met; null when unticked.</param>
public sealed record CriterionTick(string Objective, int Index, string Text, bool Ticked, string? Evidence);
