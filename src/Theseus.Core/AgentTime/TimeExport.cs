using System.Globalization;
using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Persistence;

namespace Theseus.Core.AgentTime;

public sealed record ExportSession(string Card, string SessionId, long Seconds, long ExcludedSilenceSeconds, int ExcludedSilences);

/// <param name="Reason">The tool call that made it count, or that it only read.</param>
public sealed record ExportSubAgent(
    string Card,
    string SessionId,
    string AgentId,
    string? AgentType,
    string? Description,
    long Seconds,
    string Reason,
    long ExcludedSilenceSeconds,
    int ExcludedSilences);

/// <summary>One ticket on one local day.</summary>
/// <param name="AgentSeconds">The figure to post: the day's agent time not handed out by an earlier export.</param>
/// <param name="TotalAgentSeconds">The day's agent time as measured now; the three lists break this figure down.</param>
/// <param name="IsDelta">An earlier export already handed out part of this day, so <paramref name="AgentSeconds"/> is only the rest.</param>
/// <param name="AttendedSeconds">For information; never posted.</param>
/// <param name="ExcludedSilenceSeconds">The awake time of the silences over the limit on this day; for information, never in any agent figure.</param>
public sealed record ExportEntry(
    string? Ticket,
    DateOnly Day,
    long AgentSeconds,
    long TotalAgentSeconds,
    long PreviouslyExportedSeconds,
    bool IsDelta,
    long AttendedSeconds,
    long ExcludedSilenceSeconds,
    int ExcludedSilences,
    IReadOnlyList<ExportSession> Sessions,
    IReadOnlyList<ExportSubAgent> SubAgentsCounted,
    IReadOnlyList<ExportSubAgent> SubAgentsNotCounted);

/// <summary>A day whose agent time is now less than was already handed out. Nothing is exported for it; the owner decides.</summary>
public sealed record ExportCorrection(
    string Ticket, DateOnly Day, long PreviouslyExportedSeconds, long TotalAgentSeconds, long DifferenceSeconds);

/// <param name="NoTicket">Time on cards with no ticket, for information: it is never remembered as handed out.</param>
public sealed record TimeExportDocument(
    int SchemaVersion,
    string Id,
    DateTimeOffset CreatedUtc,
    string TimeZone,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ExportEntry> Entries,
    IReadOnlyList<ExportCorrection> Corrections,
    IReadOnlyList<ExportEntry> NoTicket)
{
    public const int CurrentSchemaVersion = 2;

    public long AgentSeconds => Entries.Sum(entry => entry.AgentSeconds);
}

/// <param name="Path">Null when there was nothing to hand out or report, and so no file.</param>
public sealed record TimeExportResult(TimeExportDocument Document, string? Path);

public sealed record ExportPosted(DateTimeOffset AtUtc, string Message, string? Url);

public sealed record ExportRecord(
    string Id,
    string File,
    DateTimeOffset CreatedUtc,
    DateOnly From,
    DateOnly To,
    int Entries,
    long AgentSeconds,
    int Corrections,
    ExportPosted? Posted,
    string? LastPostOutcome);

public sealed class ExportLedgerData
{
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Agent seconds already handed out, by <c>TICKET|yyyy-MM-dd</c>.</summary>
    public Dictionary<string, long> HandedOut { get; set; } = [];

    public List<ExportRecord> Exports { get; set; } = [];
}

/// <summary>What has been exported, so the same day and ticket is never handed out twice as new.</summary>
public sealed class TimeExportLedger(string ledgerFile)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static string Key(string ticket, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"{ticket.ToUpperInvariant()}|{day:yyyy-MM-dd}");

    /// <exception cref="InvalidDataException">The ledger exists but cannot be read.</exception>
    public async Task<ExportLedgerData> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Reads the ledger, lets <paramref name="change"/> alter it, and writes it back, as one step.</summary>
    public async Task<T> ChangeAsync<T>(Func<ExportLedgerData, CancellationToken, Task<T>> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ExportLedgerData data = await LoadAsync(cancellationToken).ConfigureAwait(false);
            T result = await change(data, cancellationToken).ConfigureAwait(false);
            string text = JsonSerializer.Serialize(data, TheseusJson.Readable);

            await Task.Run(() => AtomicFile.WriteAllText(ledgerFile, text), cancellationToken).ConfigureAwait(false);

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ExportLedgerData> LoadAsync(CancellationToken cancellationToken)
    {
        string text;

        try
        {
            text = await File.ReadAllTextAsync(ledgerFile, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new ExportLedgerData();
        }

        try
        {
            ExportLedgerData? data = JsonSerializer.Deserialize<ExportLedgerData>(text, TheseusJson.Readable);

            if (data is { SchemaVersion: 1, HandedOut: not null, Exports: not null })
            {
                return data;
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The export ledger {ledgerFile} is not valid: {exception.Message}", exception);
        }

        throw new InvalidDataException($"The export ledger {ledgerFile} is not a version 1 ledger.");
    }
}

/// <summary>Writes the export document for a range of local days and remembers what it handed out.</summary>
public sealed class TimeExporter(AgentTimeService service, TimeExportLedger ledger, AgentTimePaths paths, ISystemClock clock)
{
    /// <exception cref="ArgumentException">The range ends before it starts.</exception>
    public async Task<TimeExportResult> ExportAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from)
        {
            throw new ArgumentException($"The range {from:yyyy-MM-dd} to {to:yyyy-MM-dd} ends before it starts.");
        }

        IReadOnlyList<TicketDay> table = await service.TableAsync(from, to, toNow: false, cancellationToken).ConfigureAwait(false);

        string? written = null;

        try
        {
            return await ledger.ChangeAsync((data, token) => HandOutAsync(table, data, from, to, path => written = path, token),
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A document the ledger does not remember would be handed out again as new by the next export.
            if (written is not null)
            {
                File.Delete(written);
            }

            throw;
        }
    }

    private async Task<TimeExportResult> HandOutAsync(
        IReadOnlyList<TicketDay> table, ExportLedgerData data, DateOnly from, DateOnly to, Action<string> wrote, CancellationToken token)
    {
        DateTimeOffset now = clock.UtcNow;
        List<ExportEntry> entries = [];
        List<ExportCorrection> corrections = [];
        List<ExportEntry> noTicket = [];
        Dictionary<string, long> handingOut = [];

        foreach (TicketDay cell in table.OrderBy(cell => cell.Day).ThenBy(cell => cell.Ticket, StringComparer.OrdinalIgnoreCase))
        {
            long total = Whole(cell.AgentSeconds);

            if (cell.Ticket is not { } ticket)
            {
                if (total > 0 || Whole(cell.AttendedSeconds) > 0)
                {
                    noTicket.Add(Entry(cell, total, total, 0));
                }

                continue;
            }

            string key = TimeExportLedger.Key(ticket, cell.Day);
            long before = data.HandedOut.GetValueOrDefault(key);

            if (total < before)
            {
                corrections.Add(new ExportCorrection(ticket, cell.Day, before, total, total - before));
            }
            else if (total > before)
            {
                entries.Add(Entry(cell, total - before, total, before));
                handingOut[key] = total;
            }
        }

        string id = string.Create(CultureInfo.InvariantCulture, $"{now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        TimeExportDocument document = new(TimeExportDocument.CurrentSchemaVersion, id, now, service.Zone.Id, from, to,
            entries, corrections, noTicket);

        if (entries.Count == 0 && corrections.Count == 0 && noTicket.Count == 0)
        {
            return new TimeExportResult(document, null);
        }

        string path = Path.Combine(paths.ExportsDirectory, $"export-{id}.json");
        string text = JsonSerializer.Serialize(document, TheseusJson.Readable);

        await Task.Run(() => AtomicFile.WriteAllText(path, text), token).ConfigureAwait(false);
        wrote(path);

        foreach ((string key, long seconds) in handingOut)
        {
            data.HandedOut[key] = seconds;
        }

        data.Exports.Add(new ExportRecord(id, path, now, from, to, entries.Count, document.AgentSeconds, corrections.Count, null, null));

        return new TimeExportResult(document, path);
    }

    private static ExportEntry Entry(TicketDay cell, long agentSeconds, long total, long before) =>
        new(cell.Ticket, cell.Day, agentSeconds, total, before, before > 0, Whole(cell.AttendedSeconds),
            Whole(cell.ExcludedSeconds), cell.ExcludedSilences,
            [
                .. cell.Shares.Where(share => !share.Source.IsSubAgent)
                    .Select(share => new ExportSession(share.CardKey, share.Source.SessionId, Whole(share.Seconds),
                        Whole(share.ExcludedSeconds), share.ExcludedSilences)),
            ],
            [.. cell.Shares.Where(share => share.Source.IsSubAgent && share.Source.Counted).Select(SubAgent)],
            [.. cell.Shares.Where(share => share.Source.IsSubAgent && !share.Source.Counted).Select(SubAgent)]);

    private static ExportSubAgent SubAgent(SourceShare share) =>
        new(share.CardKey, share.Source.SessionId, share.Source.AgentId!, share.Source.AgentType, share.Source.Description,
            Whole(share.Seconds), share.Source.Why, Whole(share.ExcludedSeconds), share.ExcludedSilences);

    private static long Whole(double seconds) => (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
}
