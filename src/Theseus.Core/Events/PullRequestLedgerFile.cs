using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Persistence;

namespace Theseus.Core.Events;

/// <summary>
/// The ledger on disk, so a restart compares the first state it is sent with what was known before
/// it and announces nothing a second time.
/// </summary>
public sealed class PullRequestLedgerFile
{
    public const int SchemaVersion = 1;

    private readonly string _path;

    public PullRequestLedgerFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
    }

    public string Path => _path;

    public static string PathIn(TheseusPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        return System.IO.Path.Combine(paths.DataDirectory, "events", "pull-requests.json");
    }

    /// <exception cref="InvalidDataException">The file is not a ledger this build can read.</exception>
    public async Task<PullRequestLedger> ReadAsync(CancellationToken cancellationToken)
    {
        string text;

        try
        {
            text = await File.ReadAllTextAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new PullRequestLedger();
        }

        try
        {
            Stored? stored = JsonSerializer.Deserialize<Stored>(text, TheseusJson.Readable);

            if (stored is null || stored.SchemaVersion != SchemaVersion || stored.PullRequests is null)
            {
                throw new InvalidDataException(
                    $"The pull request ledger {_path} has schemaVersion {stored?.SchemaVersion.ToString() ?? "missing"}; this build reads version {SchemaVersion}. Move the file aside to start a new ledger.");
            }

            return new PullRequestLedger(stored.PullRequests);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The pull request ledger {_path} is not valid: {exception.Message} Move the file aside to start a new ledger.", exception);
        }
    }

    public Task WriteAsync(PullRequestLedger ledger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);

        string text = JsonSerializer.Serialize(new Stored(SchemaVersion, ledger.Records), TheseusJson.Readable);

        return Task.Run(() => AtomicFile.WriteAllText(_path, text), cancellationToken);
    }

    private sealed record Stored(int SchemaVersion, IReadOnlyList<PullRequestRecord>? PullRequests);
}
