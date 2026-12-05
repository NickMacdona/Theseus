namespace Theseus.Hook;

/// <summary>
/// Every file and folder the hook reads or writes. The hook runs in other people's sessions and must agree with the
/// board on these paths without being configured, so the program passes the board's own defaults; a test passes
/// folders of its own.
/// </summary>
/// <param name="StopRequests">Where the board leaves stop requests.</param>
/// <param name="Tells">Where the board leaves text for a session's next turn.</param>
/// <param name="PermissionPrompts">Where the hook records a prompt that stopped a session.</param>
/// <param name="OwnerQuestions">Where the hook records a question a session asked the owner.</param>
/// <param name="StatusSeen">Where the hook remembers which Theseus status each session last saw.</param>
/// <param name="StatusFile">The file Theseus writes while it runs.</param>
/// <param name="FailureLog">Where the hook records its own failures, which it never shows to the session.</param>
public sealed record HookFolders(
    string StopRequests,
    string Tells,
    string PermissionPrompts,
    string OwnerQuestions,
    string StatusSeen,
    string StatusFile,
    string FailureLog);
