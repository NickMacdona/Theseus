namespace Theseus.Tests.Architecture;

/// <summary>A shell file a branch changed, with how many lines it added and deleted.</summary>
public sealed record ShellFileChange(string File, int Added, int Deleted);
