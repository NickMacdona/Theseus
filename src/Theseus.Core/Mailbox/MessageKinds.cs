using System.Collections.Concurrent;

namespace Theseus.Core.Mailbox;

/// <summary>
/// The kinds of message the board can send. A feature registers its kinds at start-up; a message of
/// a kind nobody registered is refused when it is enqueued.
/// </summary>
public sealed class MessageKinds
{
    public const string Stop = "stop";

    /// <summary>
    /// A stop is delivered where it always was: when a turn ends, or with the user's next prompt. It is
    /// kept away from session start because a session that starts after a stop was asked is not the
    /// session that was asked.
    /// </summary>
    public static readonly MessageKindInfo StopKind = new(
        Stop, MessageUrgency.Interrupt, DeliverMidTurn: false, BlocksTurnEnd: true, DeliverOnSessionStart: false);

    private readonly ConcurrentDictionary<string, MessageKindInfo> _kinds = new(StringComparer.Ordinal);

    public MessageKinds() => Register(StopKind);

    public IReadOnlyList<MessageKindInfo> All => [.. _kinds.Values.OrderBy(kind => kind.Kind, StringComparer.Ordinal)];

    /// <exception cref="InvalidOperationException">The kind is already registered with different rules.</exception>
    public void Register(MessageKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);

        if (!IsName(kind.Kind))
        {
            throw new ArgumentException(
                $"'{kind.Kind}' is not a message kind name. Use lower-case letters, digits, dots and hyphens.", nameof(kind));
        }

        MessageKindInfo registered = _kinds.GetOrAdd(kind.Kind, kind);

        if (registered != kind)
        {
            throw new InvalidOperationException(
                $"The message kind '{kind.Kind}' is already registered with different rules ({registered}); it cannot also be {kind}.");
        }
    }

    public MessageKindInfo? Find(string? kind) =>
        kind is not null && _kinds.TryGetValue(kind, out MessageKindInfo? found) ? found : null;

    /// <exception cref="InvalidOperationException">Nothing registered the kind.</exception>
    public MessageKindInfo Require(string kind) =>
        Find(kind) ?? throw new InvalidOperationException(
            $"The message kind '{kind}' is not registered. Registered kinds: {string.Join(", ", All.Select(known => known.Kind))}.");

    /// <summary>A new message of a registered kind, with the kind's urgency and a fresh identifier.</summary>
    public SessionMessage Create(
        string cardKey,
        string? sessionId,
        string kind,
        string text,
        DateTimeOffset createdUtc,
        TimeSpan? lifetime = null,
        string? pointer = null) =>
        new(SessionMessage.NewId(), cardKey, sessionId, kind, text, createdUtc,
            lifetime is { } life ? createdUtc + life : null, Require(kind).DefaultUrgency, pointer);

    private static bool IsName(string? kind) =>
        !string.IsNullOrEmpty(kind)
        && kind.Length <= 64
        && kind.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '.' or '-');
}
