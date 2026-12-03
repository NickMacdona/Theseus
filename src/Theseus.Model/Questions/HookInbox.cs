using System.Text.Json;
using Theseus.Contracts;
using Theseus.Model.Persistence;

namespace Theseus.Model.Questions;

/// <summary>
/// Where the hook posts what it sees, one folder per session, so the hook never rewrites a file the app writes. It works
/// whether or not the app is running: facts wait until the app next reads that session.
/// </summary>
public sealed class HookInbox
{
    private readonly string _root;

    /// <summary>
    /// The inbox in the questions folder, which the board and the hook both find without being configured.
    /// </summary>
    public HookInbox(string questionsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questionsRoot);
        _root = Path.Combine(questionsRoot, "inbox");
    }

    /// <summary>The sessions with facts waiting.</summary>
    public IReadOnlyList<string> Sessions() => new ExchangeFolder(_root).Folders();

    /// <summary>Posts a fact; whether it was written.</summary>
    public bool Post(HookFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);

        return FolderFor(fact.SessionId) is { } folder && folder.Create(JsonSerializer.Serialize(fact, TheseusJson.Compact), fact.AtUtc) is not null;
    }

    /// <summary>The session's facts not yet applied, oldest first, each with what removes it once applied.</summary>
    public IReadOnlyList<(HookFact Fact, Action Remove)> Waiting(string? sessionId)
    {
        if (FolderFor(sessionId) is not { } folder)
        {
            return [];
        }

        List<(HookFact, Action)> waiting = [];

        foreach (string name in folder.Names())
        {
            string? text = folder.Read(name);

            if (Parse(text) is { } fact)
            {
                waiting.Add((fact, () => folder.Remove(name)));
            }
            else if (text is not null)
            {
                folder.Remove(name);
            }
        }

        return waiting;
    }

    private static HookFact? Parse(string? text)
    {
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<HookFact>(text, TheseusJson.Compact);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The identifier arrives from a hook's standard input, so it becomes a path only once it parses as a session id.
    private ExchangeFolder? FolderFor(string? sessionId) =>
        Guid.TryParseExact(sessionId, "D", out Guid id) ? new ExchangeFolder(Path.Combine(_root, id.ToString("D"))) : null;
}
