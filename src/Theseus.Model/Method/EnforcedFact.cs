namespace Theseus.Model.Method;

/// <summary>Something Theseus checks for itself, rather than leaving to the session.</summary>
/// <param name="Title">What it is, in a few words.</param>
/// <param name="Text">What Theseus does, in plain words.</param>
public sealed record EnforcedFact(string Title, string Text);
