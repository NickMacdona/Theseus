namespace Theseus.Model.Diagnostics;

/// <summary>How long one named step or phase took. A nested step is named by its path, outermost first.</summary>
public sealed record StepTime(string Name, TimeSpan Took);
