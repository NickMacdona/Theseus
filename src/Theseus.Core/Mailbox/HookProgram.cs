using Theseus.Core.Abstractions;
using Theseus.Core.Locks;
using Theseus.Core.Stopping;

namespace Theseus.Core.Mailbox;

/// <summary>
/// The hook executable's whole behaviour, kept here so it is tested without starting a process.
/// The first argument selects a mode; none means <c>deliver</c>, which is what a hook registered by
/// hand before modes existed runs.
/// </summary>
public static class HookProgram
{
    public const string DeliverMode = "deliver";

    public const string GuardMode = "guard";

    /// <summary>Claude Code blocks on exit code 2 and reports any other non-zero code without blocking.</summary>
    public const int NonBlockingError = 1;

    public static StopHookDelivery Run(
        IReadOnlyList<string> arguments,
        Func<string?> readStandardInput,
        Func<string, string?> environment,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(readStandardInput);
        ArgumentNullException.ThrowIfNull(environment);

        string mode = arguments.Count == 0 ? DeliverMode : arguments[0];

        return mode switch
        {
            DeliverMode => Deliver(readStandardInput, environment, now),
            GuardMode => Guard(readStandardInput, environment, now),
            _ => new StopHookDelivery(string.Empty,
                $"Theseus.Hook: '{mode}' is not a mode. The modes are {DeliverMode} and {GuardMode}.", NonBlockingError),
        };
    }

    /// <summary>
    /// A hook that fails must not take the session's turn with it, so every failure ends as silence
    /// with exit 0, and the reason goes to a file under the data folder.
    /// </summary>
    private static StopHookDelivery Deliver(Func<string?> readStandardInput, Func<string, string?> environment, DateTimeOffset now)
    {
        try
        {
            return new DeliverHook(TheseusPaths.FromEnvironment(environment), environment).Run(readStandardInput(), now);
        }
        catch (Exception exception)
        {
            Record(environment, exception, now);

            return StopHookDelivery.Silent;
        }
    }

    /// <summary>
    /// The guard decides its own failures (<see cref="LockGuardHook"/>); what reaches here is a fault
    /// in the guard itself, which cannot say what the command touches, so it is recorded and let through.
    /// </summary>
    private static StopHookDelivery Guard(Func<string?> readStandardInput, Func<string, string?> environment, DateTimeOffset now)
    {
        try
        {
            return LockGuardHook.Run(readStandardInput, environment, now);
        }
        catch (Exception exception)
        {
            Record(environment, exception, now);

            return StopHookDelivery.Silent;
        }
    }

    private static void Record(Func<string, string?> environment, Exception exception, DateTimeOffset now)
    {
        try
        {
            // Only the data folder is read: a bad Claude home must not also lose the record of it.
            string path = TheseusPaths.FromEnvironment(name => name == TheseusPaths.DataVariable ? environment(name) : null)
                .HookErrorLogFile;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{now.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}Z {exception}{Environment.NewLine}");
        }
        catch (Exception)
        {
        }
    }
}
