namespace Theseus.Model.Projects;

/// <summary>A new round of requirements and the objectives it adds or reopens.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Why">Why the requirements changed.</param>
/// <param name="By">Who changed them.</param>
/// <param name="Began">The day it began.</param>
/// <param name="Objectives">The objectives it adds or reopens, by number.</param>
public sealed record RoundRecord(string Name, string Why, string By, DateOnly Began, IReadOnlyList<string> Objectives);
