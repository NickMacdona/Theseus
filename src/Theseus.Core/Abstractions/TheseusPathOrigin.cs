namespace Theseus.Core.Abstractions;

/// <summary>Where one of the roots in <see cref="TheseusPaths"/> came from, so startup can log it.</summary>
public enum TheseusPathOrigin
{
    Given,
    Environment,
    Default,
}
