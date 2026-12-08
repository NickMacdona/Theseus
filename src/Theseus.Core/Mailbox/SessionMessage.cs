using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace Theseus.Core.Mailbox;

/// <summary>
/// One small message waiting for a card's session. Build one with <see cref="MessageKinds.Create"/>,
/// which fills in the identifier and the kind's urgency.
/// </summary>
/// <param name="SessionId">The one session it is for, or null for whichever session of the card takes a turn next.</param>
/// <param name="Pointer">The path of a file holding the detail that does not fit in <paramref name="Text"/>.</param>
public sealed record SessionMessage(
    string Id,
    string CardKey,
    string? SessionId,
    string Kind,
    string Text,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ExpiresUtc,
    MessageUrgency Urgency,
    string? Pointer)
{
    /// <summary>
    /// Claude Code truncates hook context above a few thousand characters, so a message carries the
    /// fact and points at a file for the rest.
    /// </summary>
    public const int MaxTextLength = 1024;

    public const int MaxPointerLength = 512;

    private static readonly IReadOnlyDictionary<string, string> NoAttributes =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());

    /// <summary>What the sender needs back when it reads the message again. Never shown to the session.</summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } = NoAttributes;

    /// <summary>Leads the delivered text, so it survives truncation and can be found in the transcript afterwards.</summary>
    [JsonIgnore]
    public string Token => TokenFor(Id);

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    public static string TokenFor(string id) => $"[board:{id}]";

    /// <summary>The text a session is given.</summary>
    public string Render() => string.IsNullOrWhiteSpace(Pointer)
        ? $"{Token} {Text}"
        : $"{Token} {Text}\nDetail: {Pointer}";
}
