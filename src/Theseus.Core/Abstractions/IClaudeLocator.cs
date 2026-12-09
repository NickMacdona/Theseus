namespace Theseus.Core.Abstractions;

/// <summary>Finds the Claude Code executable a launch should start.</summary>
public interface IClaudeLocator
{
    /// <summary>The resolved path, or null when Claude Code cannot be found.</summary>
    string? Locate();

    /// <summary>What was found and by which rule, or the failure naming every place that was tried.</summary>
    Launching.ClaudeLocation Find();
}
