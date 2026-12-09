using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Persistence;

namespace Theseus.Core.Cards;

/// <summary>Card sections as <c>&lt;cards root&gt;/&lt;card key&gt;/&lt;section&gt;.json</c>.</summary>
public sealed class CardDataStore : ICardDataStore
{
    public const int SchemaVersion = 1;

    private const string VersionProperty = "schemaVersion";
    private const string ValueProperty = "value";

    private readonly CardPaths _paths;

    public CardDataStore(string cardsRoot) => _paths = new CardPaths(cardsRoot);

    /// <inheritdoc />
    public async Task<T?> ReadAsync<T>(string cardKey, string section, CancellationToken cancellationToken)
    {
        string path = _paths.SectionFile(cardKey, section);
        string text;

        try
        {
            text = await AtomicFile.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return default;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CardDataException(path, $"The card file {path} could not be read: {exception.Message}", exception);
        }

        try
        {
            if (JsonNode.Parse(text) is not JsonObject envelope)
            {
                throw new CardDataException(path, $"The card file {path} is not a JSON object.");
            }

            if (envelope[VersionProperty] is not JsonValue versionNode
                || !versionNode.TryGetValue(out int version)
                || version != SchemaVersion)
            {
                throw new CardDataException(path,
                    $"The card file {path} has {VersionProperty} {envelope[VersionProperty]?.ToJsonString() ?? "missing"}; this build reads version {SchemaVersion}.");
            }

            return envelope[ValueProperty].Deserialize<T>(TheseusJson.Readable);
        }
        catch (JsonException exception)
        {
            throw new CardDataException(path, $"The card file {path} is not valid: {exception.Message}", exception);
        }
    }

    /// <inheritdoc />
    public async Task WriteAsync<T>(string cardKey, string section, T value, CancellationToken cancellationToken)
    {
        string path = _paths.SectionFile(cardKey, section);

        JsonObject envelope = new()
        {
            [VersionProperty] = SchemaVersion,
            [ValueProperty] = JsonSerializer.SerializeToNode(value, TheseusJson.Readable),
        };

        string text = envelope.ToJsonString(TheseusJson.Readable);

        using IDisposable gate = await CardFileGate.EnterAsync(path, cancellationToken).ConfigureAwait(false);

        try
        {
            await Task.Run(() => AtomicFile.WriteAllText(path, text), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The atomic write leaves its temporary file behind when the final move is refused.
            File.Delete(path + ".tmp");

            throw;
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> CardsWithAsync(string section, CancellationToken cancellationToken)
    {
        string fileName = CardPaths.SectionFileName(section);

        return Task.Run<IReadOnlyList<string>>(() =>
        {
            if (!Directory.Exists(_paths.Root))
            {
                return [];
            }

            List<string> keys = [];

            foreach (string folder in Directory.EnumerateDirectories(_paths.Root))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (File.Exists(Path.Combine(folder, fileName)))
                {
                    keys.Add(Path.GetFileName(folder));
                }
            }

            keys.Sort(StringComparer.OrdinalIgnoreCase);

            return keys;
        }, cancellationToken);
    }
}
