namespace Theseus.Model.Method;

/// <summary>A file of the method that could not be read, and why.</summary>
/// <param name="Path">The file, under the method folder.</param>
/// <param name="Line">The line it could not read.</param>
/// <param name="Reason">Why, in plain words.</param>
public sealed record MethodProblem(string Path, int Line, string Reason)
{
    /// <summary>What the screen says in its place.</summary>
    public string Text => $"This file could not be read: line {Line}, {Reason}.";
}
