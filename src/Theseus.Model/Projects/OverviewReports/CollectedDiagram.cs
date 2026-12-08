namespace Theseus.Model.Projects;

/// <summary>A diagram found in a project's records, copied whole, with where it came from.</summary>
/// <param name="Source">The file it is in.</param>
/// <param name="Heading">The heading it sits under, or empty when it sits under none.</param>
/// <param name="Text">The diagram's Mermaid text, as written.</param>
public sealed record CollectedDiagram(string Source, string Heading, string Text);
