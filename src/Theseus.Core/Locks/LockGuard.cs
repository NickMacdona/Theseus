using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Pack;
using Theseus.Core.Stopping;

namespace Theseus.Core.Locks;

/// <summary>What the guard decided for one shell command.</summary>
/// <param name="Reason">Why the command is refused; null when it may run.</param>
/// <param name="Error">A fault that left the guard unable to check, for the hook's error log.</param>
public sealed record LockGuardDecision(string? Reason, string? Error)
{
    public static LockGuardDecision Allow { get; } = new(null, null);

    public bool Denied => Reason is not null;
}

/// <summary>
/// Refuses a shell command that touches a lock to every card but the lock's holder. It reads the
/// command line only: a script that touches the resource indirectly is not caught.
/// </summary>
public static class LockGuard
{
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    /// <param name="definitions">Reads the lock definitions; throws <see cref="LockFileException"/> when it cannot.</param>
    /// <param name="state">Reads the lock state; throws <see cref="LockFileException"/> when it cannot.</param>
    public static LockGuardDecision Decide(
        string? command,
        string? cardKey,
        Func<IReadOnlyList<PackLock>> definitions,
        Func<IReadOnlyList<LockState>> state,
        DateTimeOffset nowUtc,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(zone);

        if (string.IsNullOrEmpty(command))
        {
            return LockGuardDecision.Allow;
        }

        IReadOnlyList<PackLock> locks;

        try
        {
            locks = definitions();
        }
        catch (LockFileException exception)
        {
            return new LockGuardDecision(null, $"The lock guard let a command through unchecked: {exception.Message}");
        }

        List<string> matched;

        try
        {
            matched = [.. locks.Where(packLock => Touches(command, packLock)).Select(packLock => packLock.Name)];
        }
        catch (ArgumentException exception)
        {
            return new LockGuardDecision(null, $"The lock guard let a command through unchecked: a command pattern is not valid: {exception.Message}");
        }

        if (matched.Count == 0)
        {
            return LockGuardDecision.Allow;
        }

        if (string.IsNullOrWhiteSpace(cardKey))
        {
            return Deny(matched.Select(LockText.GuardNotACard));
        }

        IReadOnlyList<LockState> states;

        try
        {
            states = state();
        }
        catch (LockFileException exception)
        {
            return Deny(matched.Select(name => LockText.GuardStateUnreadable(name, exception.Message)));
        }

        List<string> reasons = [];

        foreach (string name in matched)
        {
            LockState? found = states.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

            if (found is null)
            {
                reasons.Add(LockText.GuardStateUnreadable(name, "the state file holds no entry for it"));
            }
            else if (found.Holder is null)
            {
                reasons.Add(LockText.GuardFree(name));
            }
            else if (!found.IsHeldBy(cardKey))
            {
                reasons.Add(LockText.GuardHeldByOther(name, found.Holder, nowUtc, zone));
            }
        }

        return reasons.Count == 0 ? LockGuardDecision.Allow : Deny(reasons);
    }

    /// <summary>Whether any of the lock's patterns is found in the command line, ignoring case.</summary>
    public static bool Touches(string command, PackLock packLock)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(packLock);

        foreach (string pattern in packLock.CommandPatterns)
        {
            try
            {
                if (Regex.IsMatch(command, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTimeout))
                {
                    return true;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // A pattern too slow to decide protects the command rather than letting it through.
                return true;
            }
        }

        return false;
    }

    private static LockGuardDecision Deny(IEnumerable<string> reasons) => new(string.Join(" ", reasons), null);
}

/// <summary>
/// The hook executable's <c>guard</c> mode, registered for <c>PreToolUse</c> on the shell tools.
/// Unlike delivery it fails closed for a command that touches a lock; it lets a command through only
/// when it cannot tell what is protected, and records why.
/// </summary>
public static class LockGuardHook
{
    public static StopHookDelivery Run(Func<string?> readStandardInput, Func<string, string?> environment, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(readStandardInput);
        ArgumentNullException.ThrowIfNull(environment);

        string? command = Command(readStandardInput());

        if (string.IsNullOrEmpty(command))
        {
            return StopHookDelivery.Silent;
        }

        LockPaths paths;

        try
        {
            paths = LockPaths.In(TheseusPaths.FromEnvironment(name => name == TheseusPaths.DataVariable ? environment(name) : null).DataDirectory);
        }
        catch (InvalidOperationException exception)
        {
            Record(environment, $"The lock guard let a command through unchecked: {exception.Message}", nowUtc);

            return StopHookDelivery.Silent;
        }

        LockGuardDecision decision = LockGuard.Decide(
            command,
            environment(LaunchComposer.CardVariable),
            () => LockFiles.ReadDefinitions(paths.DefinitionsFile),
            () => LockFiles.ReadState(paths.StateFile),
            nowUtc,
            TimeZoneInfo.Local);

        if (decision.Error is { } error)
        {
            Record(environment, error, nowUtc);
        }

        return decision.Reason is { } reason ? new StopHookDelivery(DenyJson(reason), string.Empty, 0) : StopHookDelivery.Silent;
    }

    /// <summary>The <c>tool_input.command</c> of a <c>PreToolUse</c> payload, or null when it has none.</summary>
    public static string? Command(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(payload.TrimStart('﻿', '​'));

            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("tool_input", out JsonElement input)
                   && input.ValueKind == JsonValueKind.Object
                   && input.TryGetProperty("command", out JsonElement command)
                   && command.ValueKind == JsonValueKind.String
                ? command.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string DenyJson(string reason)
    {
        using MemoryStream buffer = new();

        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("hookSpecificOutput");
            writer.WriteString("hookEventName", "PreToolUse");
            writer.WriteString("permissionDecision", "deny");
            writer.WriteString("permissionDecisionReason", reason);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void Record(Func<string, string?> environment, string error, DateTimeOffset nowUtc)
    {
        try
        {
            string path = TheseusPaths.FromEnvironment(name => name == TheseusPaths.DataVariable ? environment(name) : null).HookErrorLogFile;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{nowUtc.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}Z guard: {error}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
        }
    }
}
