namespace Theseus.Model.Projects;

/// <summary>A workstream's report as an overview shows it: where it is, what became of it, and what the records lack.</summary>
/// <param name="Document">The report's full path, or null when it has none.</param>
/// <param name="State">What became of it, in plain words.</param>
/// <param name="Gap">What the records lack about it, or null.</param>
public sealed record WorkstreamReport(string? Document, string State, string? Gap);
