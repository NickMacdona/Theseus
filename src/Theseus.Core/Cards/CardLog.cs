using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Cards;

/// <summary>A card's history as <c>&lt;cards root&gt;/&lt;card key&gt;/log.jsonl</c>, one entry per line.</summary>
public sealed class CardLog : ICardLog
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly CardPaths _paths;

    public CardLog(string cardsRoot) => _paths = new CardPaths(cardsRoot);

    /// <inheritdoc />
    public async Task AppendAsync(string cardKey, CardLogEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        string path = _paths.LogFile(cardKey);
        byte[] line = Encoding.GetBytes(JsonSerializer.Serialize(entry, TheseusJson.Compact) + "\n");

        using IDisposable gate = await CardFileGate.EnterAsync(path, cancellationToken).ConfigureAwait(false);

        Directory.CreateDirectory(_paths.FolderFor(cardKey));

        await using FileStream stream = new(path, FileMode.Append, FileAccess.Write, FileShare.Read,
            bufferSize: 4096, useAsync: true);

        // One write per entry, so a reader never sees half a line from this process.
        await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<CardLogEntry> ReadAsync(
        string cardKey, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string path = _paths.LogFile(cardKey);

        if (!File.Exists(path))
        {
            yield break;
        }

        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
        using StreamReader reader = new(stream, Encoding);

        int number = 0;

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            number++;

            if (line.Length == 0)
            {
                continue;
            }

            yield return Parse(path, number, line);
        }
    }

    private static CardLogEntry Parse(string path, int number, string line)
    {
        try
        {
            return JsonSerializer.Deserialize<CardLogEntry>(line, TheseusJson.Compact)
                   ?? throw new CardDataException(path, $"Line {number} of the card log {path} is empty JSON.");
        }
        catch (JsonException exception)
        {
            throw new CardDataException(path, $"Line {number} of the card log {path} is not valid: {exception.Message}",
                exception);
        }
    }
}
