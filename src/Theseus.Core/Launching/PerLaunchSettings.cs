using System.Text.Json.Nodes;
using Theseus.Core.Mailbox;
using Theseus.Core.Persistence;

namespace Theseus.Core.Launching;

/// <summary>
/// The settings file a launch gives Claude Code with <c>--settings</c>. It holds a hooks block and
/// nothing else: Claude Code adds hooks from this file to the user's own, so the user's are never
/// copied here, and nothing in the user's settings file is ever written.
/// </summary>
public sealed class PerLaunchSettings
{
    /// <summary>
    /// A file is removed once it has not been written for this long. Claude Code reads it as a session
    /// starts and every launch writes its own, so only a session that has run without a restart for
    /// longer than this could still want an old one.
    /// </summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>
    /// Whether the board's hook also runs after every tool call, which is what delivers a message to
    /// a session in the middle of a turn. It is the one registration whose cost is paid per tool call.
    /// </summary>
    public const bool DeliverMidTurn = true;

    public static IReadOnlyList<string> BoardEvents { get; } = DeliverMidTurn
        ? [HookEvents.UserPromptSubmit, HookEvents.PostToolUse, HookEvents.Stop, HookEvents.SessionStart]
        : [HookEvents.UserPromptSubmit, HookEvents.Stop, HookEvents.SessionStart];

    private readonly string _directory;
    private readonly string _hookExecutablePath;

    public PerLaunchSettings(string directory, string hookExecutablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(hookExecutablePath);

        _directory = directory;
        _hookExecutablePath = hookExecutablePath;
    }

    /// <summary>
    /// The command that runs the board's hook. The path is quoted inside the command because Claude
    /// Code runs it through a shell, where an unquoted path with a space in it is two words.
    /// </summary>
    public static string BoardHookCommand(string hookExecutablePath) =>
        $"\"{hookExecutablePath}\" {HookProgram.DeliverMode}";

    /// <summary>Writes the file for one launch and returns its path.</summary>
    public string Write(LaunchDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (!MailboxPath.IsToken(draft.LaunchId))
        {
            throw new InvalidOperationException($"'{draft.LaunchId}' is not a launch identifier, so no settings file can be named after it.");
        }

        string path = Path.Combine(_directory, $"{draft.LaunchId}.json");

        AtomicFile.WriteAllText(path, Json(_hookExecutablePath, [.. draft.Hooks]));

        return path;
    }

    /// <summary>Removes files older than <see cref="Retention"/>, and says how many. Run on every launch.</summary>
    public int Sweep(DateTimeOffset now) => OldFiles.Delete(_directory, now, Retention);

    public static string Json(string hookExecutablePath, IReadOnlyList<LaunchHook> contributed)
    {
        ArgumentNullException.ThrowIfNull(contributed);

        string board = BoardHookCommand(hookExecutablePath);
        JsonObject hooks = [];

        foreach (LaunchHook hook in BoardEvents.Select(name => new LaunchHook(name, null, board)).Concat(contributed))
        {
            if (string.IsNullOrWhiteSpace(hook.Event) || string.IsNullOrWhiteSpace(hook.Command))
            {
                throw new InvalidOperationException("A launch hook needs both an event and a command.");
            }

            if (hooks[hook.Event] is not JsonArray registrations)
            {
                registrations = [];
                hooks[hook.Event] = registrations;
            }

            JsonObject registration = [];

            if (!string.IsNullOrEmpty(hook.Matcher))
            {
                registration["matcher"] = hook.Matcher;
            }

            registration["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = hook.Command });
            registrations.Add(registration);
        }

        return new JsonObject { ["hooks"] = hooks }.ToJsonString(TheseusJson.Readable);
    }
}
