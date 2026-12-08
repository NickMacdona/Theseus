using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Stopping;

namespace Theseus.Core.Mailbox;

/// <summary>
/// What the hook does in its <c>deliver</c> mode: hands the session whatever is waiting for its card
/// that the running event may carry, and on a session start records the identifier it saw.
///
/// It runs inside every session whose settings name it, including ones the board knows nothing
/// about, so silence is the default: no card, no output.
/// </summary>
public sealed class DeliverHook
{
    private readonly TheseusPaths _paths;
    private readonly Func<string, string?> _environment;

    public DeliverHook(TheseusPaths paths, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(environment);

        _paths = paths;
        _environment = environment;
    }

    public StopHookDelivery Run(string? standardInput, DateTimeOffset now)
    {
        if (HookInput.Parse(standardInput) is not { SessionId: { } sessionId } input
            || !MailboxPath.IsSessionId(sessionId)
            || !string.IsNullOrWhiteSpace(input.AgentId)
            || Card(sessionId) is not { } cardKey)
        {
            return StopHookDelivery.Silent;
        }

        if (input.HookEventName == HookEvents.SessionStart)
        {
            string? launchId = _environment(LaunchComposer.LaunchVariable);

            new SessionsSeen(_paths.SessionsSeenDirectory).Write(new SessionSeen(
                sessionId, input.Source, cardKey, MailboxPath.IsToken(launchId) ? launchId : null, now));
        }

        if (input.StopHookActive || input.HookEventName is null)
        {
            return StopHookDelivery.Silent;
        }

        // An empty mailbox is the case that runs after every tool call, so it is answered from the
        // directory listing alone, before anything that has to be loaded to read a message.
        string pending = Path.Combine(_paths.MailboxRoot, cardKey, MailboxPath.PendingFolder);

        if (!Directory.Exists(pending) || !Directory.EnumerateFiles(pending, "*.json").Any())
        {
            return StopHookDelivery.Silent;
        }

        IReadOnlyList<SessionMessage> claimed = new FileSessionMailbox(_paths.MailboxRoot, new MessageKinds())
            .Claim(cardKey, sessionId, input.HookEventName, now);

        return claimed.Count == 0
            ? StopHookDelivery.Silent
            : StopHookDelivery.For(input.HookEventName, DeliveryPolicy.Render(claimed));
    }

    private string? Card(string sessionId)
    {
        string? named = _environment(LaunchComposer.CardVariable);

        if (!string.IsNullOrWhiteSpace(named))
        {
            return MailboxPath.IsCardKey(named) ? named : null;
        }

        return new SessionIndex(_paths.SessionIndexDirectory).Find(sessionId)?.CardKey;
    }
}
