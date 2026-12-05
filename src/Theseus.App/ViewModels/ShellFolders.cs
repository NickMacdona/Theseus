namespace Theseus.App.ViewModels;

/// <summary>
/// Every folder and file outside the plan folder that the shell reads or writes, given to it rather than looked up, so
/// a test can point the shell at temporary folders and never at this machine's own.
/// </summary>
/// <param name="Data">Theseus's data folder.</param>
/// <param name="Install">The folder Theseus runs from, which holds the hook beside it.</param>
/// <param name="ClaudeConfig">Claude Code's user configuration folder.</param>
/// <param name="ClaudeConfigFile">Claude Code's user configuration file, which records folder trust.</param>
/// <param name="StopRequests">Where stop requests wait for the hook.</param>
/// <param name="Tells">Where text for a session's next turn waits.</param>
/// <param name="OwnerQuestions">Where sessions' questions for the owner are kept.</param>
/// <param name="PermissionPrompts">Where the hook records the prompts sessions are stopped at.</param>
/// <param name="ClaudeProjects">Claude Code's projects folder, holding transcripts and workflow runs.</param>
/// <param name="Holdouts">The root that holds each project's holdout scenarios unless its settings name another.</param>
/// <param name="HookSettings">The Claude Code settings file that registers Theseus's hook.</param>
public sealed record ShellFolders(
    string Data,
    string Install,
    string ClaudeConfig,
    string ClaudeConfigFile,
    string StopRequests,
    string Tells,
    string OwnerQuestions,
    string PermissionPrompts,
    string ClaudeProjects,
    string Holdouts,
    string HookSettings);
