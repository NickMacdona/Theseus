namespace Theseus.Model.Method;

/// <summary>Where a part of the method is written.</summary>
/// <param name="Path">The file, under the method folder, with forward slashes.</param>
/// <param name="Line">The line it starts on, from 1.</param>
public sealed record MethodSource(string Path, int Line = 1);
