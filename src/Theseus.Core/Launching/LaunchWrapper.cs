namespace Theseus.Core.Launching;

/// <summary>
/// A command the launcher starts in place of Claude Code, which is expected to start Claude Code
/// itself. It is given <c>-ClaudePath</c> and <c>-ArgsFile</c> after its own arguments.
/// </summary>
/// <param name="Command">The executable to start.</param>
/// <param name="Arguments">Its own arguments, ahead of the two the launcher adds.</param>
public sealed record LaunchWrapper(string Command, IReadOnlyList<string> Arguments)
{
    public const string ClaudePathArgument = "-ClaudePath";

    public const string ArgsFileArgument = "-ArgsFile";

    /// <summary>
    /// The wrapper's full argument vector. Claude Code's own arguments travel in a file, as a JSON
    /// array, because a prompt holds quotes and newlines that no second command line passes intact.
    /// </summary>
    public IReadOnlyList<string> ArgumentsFor(string claudeExecutablePath, string argsFilePath) =>
        [.. Arguments, ClaudePathArgument, claudeExecutablePath, ArgsFileArgument, argsFilePath];
}
