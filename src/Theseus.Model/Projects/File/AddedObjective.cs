namespace Theseus.Model.Projects;

/// <summary>An objective added to a project file.</summary>
/// <param name="Text">The file's text with it added.</param>
/// <param name="Number">Its number.</param>
/// <param name="Moved">"4.2 to 4.3, 4.3 to 4.4" for the objectives renumbered to make room for it; empty when none moved.</param>
public sealed record AddedObjective(string Text, string Number, string Moved);
